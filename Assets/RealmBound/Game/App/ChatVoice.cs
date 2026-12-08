using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LLMUnity;
using ChatMessage = RealmBound.Core.Model.ChatMessage;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Core.Social;
using UnityEngine;
using UnityEngine.Networking;

namespace RealmBound.Game.App
{
    /// <summary>
    /// Optional "smarter chat": a small language model running on the device (PC or phone, no network once downloaded)
    /// rewords what adventurers say to you so it sounds like them. It never decides what is said: the simulation writes
    /// every line, the model only rephrases it, and <see cref="ChatRewriteCheck"/> throws away any wording that changes
    /// a number or a name or adds one. Rewordings are only shown on screen; the world and the save keep the original line.
    /// Off by default; when off, or while the model is busy or missing, chat is exactly as before.
    /// </summary>
    public class ChatVoice : MonoBehaviour
    {
        public static ChatVoice I { get; private set; }

        public const string ModelFile = "Qwen3.5-2B-Q4_K_M.gguf";
        public const string ModelUrl = "https://huggingface.co/unsloth/Qwen3.5-2B-GGUF/resolve/main/Qwen3.5-2B-Q4_K_M.gguf";
        public const long ModelBytes = 1280835840;
        const float MaxWait = 12f;          // a held line shows as written if the model hasn't finished by then
        const float MaxWaitForYou = 40f;    // a reply to you is worth a longer wait: slow and right beats fast and canned
        const int MaxQueue = 2;            // busier than this, lines go out as written

        public enum State { Off, NotDownloaded, Downloading, Loading, Ready, Failed }
        public State Status { get; private set; } = State.Off;
        public float Progress { get; private set; }
        public string Error { get; private set; }
        public int Reworded { get; private set; }
        public int Kept { get; private set; }

        public static bool Enabled { get => PlayerPrefs.GetInt("rb.smartchat", 0) == 1; set => PlayerPrefs.SetInt("rb.smartchat", value ? 1 : 0); }

        /// <summary>A held line can be shown now (reworded or not).</summary>
        public event Action<ChatMessage> Released;

        LLM _llm;
        LLMAgent _agent;
        ChatRewriteCheck _check;
        Simulation _checkFor;
        UnityWebRequest _download;
        readonly Dictionary<ChatMessage, string> _shown = new Dictionary<ChatMessage, string>();
        readonly Queue<ChatMessage> _shownOrder = new Queue<ChatMessage>();
        readonly Dictionary<ChatMessage, float> _held = new Dictionary<ChatMessage, float>();
        readonly Dictionary<ChatMessage, float> _wait = new Dictionary<ChatMessage, float>();
        readonly Queue<(ChatMessage m, string prompt, string speaker, VoiceBrief brief)> _queue = new Queue<(ChatMessage, string, string, VoiceBrief)>();
        bool _busy;

        const string SystemPrompt =
            "You write one chat message for a character in an online fantasy game, in that character's own voice. " +
            "You get who they are, true facts about them, the chat so far, and the gist of what they want to say. " +
            "Say that gist naturally, the way they would type it, and answer what was said to them using the facts. " +
            "Never invent items, places, levels, prices, plans, people or events, and never promise anything the gist doesn't. " +
            "Reply with only the message: one short line, no quotes, no name in front.";

        // worked examples, given to the model as earlier turns of the conversation (small models copy these far better than rules)
        static readonly string[][] Examples =
        {
            new[] { "Character: Bramble (chatty and friendly, jokes a lot; types in lowercase with gamer slang; dreams of maxing Mining)\n" +
                    "Facts:\n- Bramble is combat level 31, total level 402, at Gullcliff Quarry.\n- Doing right now: mining iron rocks at Gullcliff Quarry.\n" +
                    "- Best skills: Mining 47, Smithing 30, Fishing 22.\n- Kira is a friend, combat level 25.\n- Mining: Bramble 47, Kira 12.\n" +
                    "Chat so far:\nKira: hey whats your mining level\n" +
                    "Gist of Bramble's next message (to Kira): 47 mining. you're 12, right? it gets better",
                    "47 mining rn, been smacking iron rocks all day lol. you're 12 right? it gets way better trust me" },
            new[] { "Character: Hollis (quiet, says little; keeps messages very short; wants to finish every quest)\n" +
                    "Facts:\n- Hollis is combat level 18, total level 210, at Brackenford.\n- Working on: doing The Runaway Familiar.\n" +
                    "- Kira is someone you don't know well, combat level 9.\n" +
                    "Chat so far:\nKira: wanna team up?\n" +
                    "Gist of Hollis's next message (to Kira): can't right now, doing my own thing",
                    "nah, busy with The Runaway Familiar. another time" },
            new[] { "Character: Wren (patient and calm; writes in polite full sentences; loves exploring)\n" +
                    "Facts:\n- Wren is combat level 40, total level 655, at Silverpine Wood.\n- Doing right now: woodcutting willow trees at Silverpine Wood.\n" +
                    "Gist of Wren's next message (nearby chat): willow trees at Silverpine Wood, peaceful",
                    "The willow trees at Silverpine Wood are lovely and peaceful today." },
            new[] { "Character: Tamsin (competitive, likes to brag; types casually; wants to be a top fighter)\n" +
                    "Facts:\n- Tamsin is combat level 52, total level 820, at Brackenford.\n- Working on: getting cooking to 20 like you asked, 17 now.\n" +
                    "- Kira is in your party, combat level 30.\n" +
                    "Chat so far:\nKira: can you lvl cooking for me\nTamsin: sure, getting cooking to 20. back soon\nKira: how's it going\n" +
                    "Gist of Tamsin's next message (to Kira): getting cooking to 20 like you asked, 17 now",
                    "17 cooking already, 20 in no time. told you I'm quick" },
        };

        public static void Ensure()
        {
            if (I != null) return;
            var go = new GameObject("ChatVoice");
            DontDestroyOnLoad(go);
            I = go.AddComponent<ChatVoice>();
        }

        void Start() { RemoveOldModels(); if (Enabled) TurnOn(); }

        /// <summary>Earlier chat models this game downloaded (only from its own models folder): no use once the model changes.</summary>
        static void RemoveOldModels()
        {
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "models");
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir))
                    if (Path.GetFileName(f) != ModelFile && Path.GetFileName(f) != ModelFile + ".part") File.Delete(f);
            }
            catch (Exception e) { Debug.LogWarning("[chat voice] " + e.Message); }
        }

        public static string ModelPath
        {
            get
            {
                var p = Path.Combine(Application.persistentDataPath, "models", ModelFile);
#if UNITY_EDITOR
                var dev = Path.Combine(LLMUnitySetup.modelDownloadPath, ModelFile);   // the copy the editor already has
                if (!File.Exists(p) && File.Exists(dev)) return dev;
#endif
                return p;
            }
        }

        public static bool Downloaded => File.Exists(ModelPath) && new FileInfo(ModelPath).Length >= ModelBytes * 98 / 100;

        // ---------------- switching on and off ----------------
        public void TurnOn()
        {
            Enabled = true;
            if (Status == State.Ready || Status == State.Loading || Status == State.Downloading) return;
            if (!Downloaded) { Status = State.NotDownloaded; return; }
            StartCoroutine(Load());
        }

        public void TurnOff()
        {
            Enabled = false;
            if (_download != null) { _download.Abort(); _download = null; }
            Unload();
            Status = State.Off;
            ReleaseAll();
        }

        public void Download()
        {
            if (Status == State.Downloading) return;
            Enabled = true;
            StartCoroutine(DoDownload());
        }

        IEnumerator DoDownload()
        {
            Status = State.Downloading; Progress = 0; Error = null;
            Directory.CreateDirectory(Path.GetDirectoryName(ModelPath));
            string part = ModelPath + ".part";
            using (var req = new UnityWebRequest(ModelUrl, UnityWebRequest.kHttpVerbGET))
            {
                req.downloadHandler = new DownloadHandlerFile(part) { removeFileOnAbort = true };
                _download = req;
                var op = req.SendWebRequest();
                while (!op.isDone) { Progress = req.downloadProgress; yield return null; }
                _download = null;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    if (Status == State.Downloading) Fail("Download failed: " + req.error);
                    if (File.Exists(part)) File.Delete(part);
                    yield break;
                }
            }
            if (File.Exists(ModelPath)) File.Delete(ModelPath);
            File.Move(part, ModelPath);
            if (!Downloaded) { Fail("The download was incomplete."); yield break; }
            yield return Load();
        }

        IEnumerator Load()
        {
            Status = State.Loading; Error = null;
            var go = new GameObject("LocalChatModel");
            go.SetActive(false);                       // configure before the components wake up
            go.transform.SetParent(transform, false);
            _llm = go.AddComponent<LLM>();
            _llm.dontDestroyOnLoad = false;
            _llm.SetModel(ModelPath);
            _llm.contextSize = 2048;
            _llm.numGPULayers = 0;                     // CPU everywhere: works on every phone and PC
            _llm.parallelPrompts = 1;
            _llm.numThreads = Mathf.Clamp(SystemInfo.processorCount - 2, 2, 8);   // leave a couple of cores for the game
            _agent = go.AddComponent<LLMAgent>();
            _agent.llm = _llm;
            _agent.systemPrompt = SystemPrompt;
            _agent.temperature = 0.7f;               // some life in it: the guard keeps it to the facts (Prime sets it per kind of request)
            _agent.numPredict = 64;
            go.SetActive(true);
            var ready = _llm.WaitUntilReady();
            while (!ready.IsCompleted) yield return null;
            if (ready.IsFaulted || _llm.failed || !_llm.started) { Fail("The model wouldn't start on this device."); yield break; }
            try { _llm.SetReasoning(false); } catch (Exception e) { Debug.LogWarning("[chat voice] " + e.Message); }
            Status = State.Ready;
        }

        void Unload()
        {
            if (_agent != null) _agent.CancelRequests();
            if (_llm != null) Destroy(_llm.gameObject);
            _llm = null; _agent = null; _busy = false; _queue.Clear(); _mode = null;
            while (_reads.Count > 0) _reads.Dequeue().done(null);
        }

        void Fail(string why)
        {
            Error = why;
            Debug.LogWarning("[chat voice] " + why);
            Unload();
            Status = State.Failed;
            ReleaseAll();
        }

        public string StatusText()
        {
            switch (Status)
            {
                case State.Off: return "Off. Adventurers chat in their own procedural voices.";
                case State.NotDownloaded: return $"Needs a one-time download of the chat model ({ModelBytes / 1048576} MB). After that it works offline.";
                case State.Downloading: return $"Downloading the chat model... {Progress * 100:0}%";
                case State.Loading: return "Loading the chat model...";
                case State.Ready: return $"On. Adventurers near you and those talking to you speak in their own words, written on this device from what's true about them ({Reworded} voiced, {Kept} kept as written).";
                default: return "Couldn't start: " + Error;
            }
        }

        // ---------------- rewording ----------------
        /// <summary>The words to show for a chat line: the accepted rewording, or the line as the simulation wrote it.</summary>
        public static string TextOf(ChatMessage m) => I != null && I._shown.TryGetValue(m, out var s) ? s : m.Text;

        /// <summary>
        /// True while a line is waiting for its rewording (don't show it yet). The first caller queues it; any later caller
        /// for the same line gets the same answer. Lines that aren't worth the wait are never held.
        /// </summary>
        public static bool Hold(ChatMessage m, Simulation sim, Adventurer me)
        {
            var v = I;
            if (v == null || v.Status != State.Ready || me == null) return false;
            if (v._held.ContainsKey(m)) return true;
            if (v._shown.ContainsKey(m) || !Worth(m, me) || v._queue.Count >= MaxQueue) return false;
            if (!sim.ById.TryGetValue(m.From, out var who)) return false;
            if (v._checkFor != sim) { v._check = new ChatRewriteCheck(sim.Db, sim.State.Adventurers.Select(a => a.Name)); v._checkFor = sim; }
            var listener = m.To == me.Id || m.ReplyTo == me.Id ? me : null;
            VoiceBrief brief;
            try { brief = sim.Chat.Brief(who, listener, m); }
            catch (Exception e) { Debug.LogWarning("[chat voice] " + e.Message); return false; }
            v._held[m] = Time.unscaledTime;
            v._wait[m] = listener != null ? MaxWaitForYou : MaxWait;
            v._queue.Enqueue((m, Prompt(m, brief), who.Name, brief));
            v.Pump();
            return true;
        }

        public static bool Holding(ChatMessage m) => I != null && I._held.ContainsKey(m);

        /// <summary>Only lines meant for you or said beside you: the model is too slow for the whole world's chatter.</summary>
        static bool Worth(ChatMessage m, Adventurer me)
        {
            if (m.From < 0 || m.From == me.Id || m.OfferId != 0 || m.Channel == ChatChannel.System) return false;
            if (string.IsNullOrWhiteSpace(m.Text) || m.Text.Length > 200) return false;
            if (m.To == me.Id || m.ReplyTo == me.Id) return true;
            return m.Channel == ChatChannel.Local && m.Location == me.Location;
        }

        // The model gets the speaker's true facts and the conversation, and the gist the simulation decided on. It writes the
        // line in their voice; AcceptVoiced throws it away if it adds any name or number that isn't in the brief, drops what
        // was decided, or promises something the simulation didn't agree to.
        static string Prompt(ChatMessage m, VoiceBrief b)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"Character: {b.Name} ({b.Persona})\nFacts:\n");
            foreach (var f in b.Facts) sb.Append("- ").Append(f).Append('\n');
            if (b.Chat.Count > 0) { sb.Append("Chat so far:\n"); foreach (var c in b.Chat) sb.Append(c).Append('\n'); }
            sb.Append($"Gist of {b.Name}'s next message ({(b.Listener != null ? "to " + b.Listener : "nearby chat")}): {m.Text}");
            return sb.ToString();
        }

        // ---------------- reading what the player meant ----------------
        const string ReadPrompt =
            "You read chat messages a player sends to another character in an online fantasy game, and say which request it is. " +
            "Answer with exactly one of these, filling in the part in angle brackets from the message, or with chat if none fits:\n" +
            "what's your <skill> level | can you level your <skill> | can you level your cooking and then supply food | can you cook me some food | " +
            "join my party | meet me at <place> | wait for me | what are you doing | give me some food | how do i train <skill> | " +
            "where do i get <item> | how much is <item> | leave the party | tell me a story | chat\n" +
            "Only use a skill, item or place the message itself talks about. Reply with only the answer.";

        static readonly string[][] ReadExamples =
        {
            new[] { "i want you to get better at fishing", "can you level your fishing" },
            new[] { "yo hows ur smithing coming along", "what's your smithing level" },
            new[] { "come hang out with me and do stuff", "join my party" },
            new[] { "honestly the weather in this game is so nice", "chat" },
            new[] { "im starving got anything to eat", "give me some food" },
            new[] { "could you whip up something tasty for me", "can you cook me some food" },
        };

        string _mode;
        readonly Queue<(string text, Action<string> done)> _reads = new Queue<(string, Action<string>)>();

        /// <summary>Put the worked examples for a kind of request in the agent's history (the agent also clears its history while it starts up).</summary>
        async System.Threading.Tasks.Task Prime(string mode = "voice")
        {
            var examples = mode == "read" ? ReadExamples : Examples;
            var inner = _agent.llmAgent;
            if (_mode == mode && inner != null && inner.GetHistory().Count == examples.Length * 2) return;
            _agent.systemPrompt = mode == "read" ? ReadPrompt : SystemPrompt;
            _agent.temperature = mode == "read" ? 0.1f : 0.7f;
            await _agent.ClearHistory();
            foreach (var ex in examples) { await _agent.AddUserMessage(ex[0]); await _agent.AddAssistantMessage(ex[1]); }
            _mode = mode;
        }

        /// <summary>True when the model can read the player's chat (it's on and loaded).</summary>
        public static bool CanRead => I != null && I.Status == State.Ready;

        /// <summary>
        /// Read what the player meant by a line the game's keyword reading didn't understand: <paramref name="done"/> gets the
        /// model's plain version of it ("can you level your cooking", "chat"), or null if it failed or took too long.
        /// The simulation checks the answer before acting on it.
        /// </summary>
        public void Read(string text, Action<string> done)
        {
            if (!CanRead) { done(null); return; }
            bool answered = false;
            void Once(string r) { if (answered) return; answered = true; done(r); }
            _reads.Enqueue((text, Once));
            StartCoroutine(GiveUpOn(Once, MaxWaitForYou));
            Pump();
        }

        IEnumerator GiveUpOn(Action<string> done, float after) { yield return new WaitForSecondsRealtime(after); done(null); }

        async void Pump()
        {
            if (_busy || _agent == null) return;
            if (_reads.Count > 0)
            {
                var read = _reads.Dequeue();
                _busy = true;
                string meant = null;
                try { await Prime("read"); meant = await _agent.Chat(read.text, null, null, false); }
                catch (Exception e) { Debug.LogWarning("[chat voice] " + e.Message); }
                _busy = false;
                if (this == null) return;
                meant = ChatRewriteCheck.Clean(meant);
                if (Debug.isDebugBuild) Debug.Log($"[chat voice] read \"{read.text}\" as \"{meant}\"");
                read.done(meant);
                if (Status == State.Ready) Pump();
                return;
            }
            while (_queue.Count > 0 && !_held.ContainsKey(_queue.Peek().m)) _queue.Dequeue();   // timed out while waiting
            if (_queue.Count == 0) return;
            var job = _queue.Dequeue();
            _busy = true;
            string reply = null;
            try { await Prime(); reply = await _agent.Chat(job.prompt, null, null, false); }
            catch (Exception e) { Debug.LogWarning("[chat voice] " + e.Message); }
            _busy = false;
            if (this == null) return;
            _wait.Remove(job.m);
            if (_held.Remove(job.m))
            {
                var line = ChatRewriteCheck.Clean(reply, job.speaker);
                string why = null;
                if (_check != null && _check.AcceptVoiced(job.m.Text, line, job.brief, out why)) { Remember(job.m, line); Reworded++; }
                else { Kept++; if (Debug.isDebugBuild) Debug.Log($"[chat voice] kept \"{job.m.Text}\" ({why ?? "no reply"}): \"{line}\""); }
                Released?.Invoke(job.m);
            }
            if (Status == State.Ready) Pump();
        }

        /// <summary>Development check: voice one line an adventurer says (to the human if <paramref name="toHuman"/>), and say whether the guard lets it through.</summary>
        public async System.Threading.Tasks.Task<string> Try(Simulation sim, Adventurer who, string text, bool toHuman = true)
        {
            if (_agent == null) return "not ready";
            if (_checkFor != sim) { _check = new ChatRewriteCheck(sim.Db, sim.State.Adventurers.Select(a => a.Name)); _checkFor = sim; }
            var m = new ChatMessage { From = who.Id, FromName = who.Name, Text = text, To = toHuman && sim.Human != null ? sim.Human.Id : -1, Channel = toHuman ? ChatChannel.Private : ChatChannel.Local };
            var brief = sim.Chat.Brief(who, toHuman ? sim.Human : null, m);
            var t0 = Time.realtimeSinceStartup;
            await Prime();
            var raw = await _agent.Chat(Prompt(m, brief), null, null, false);
            var line = ChatRewriteCheck.Clean(raw, who.Name);
            bool ok = _check.AcceptVoiced(text, line, brief, out var why);
            return $"{(Time.realtimeSinceStartup - t0):0.0}s {(ok ? "OK" : "KEPT (" + why + ")")}: {line}";
        }

        void Remember(ChatMessage m, string text)
        {
            _shown[m] = text; _shownOrder.Enqueue(m);
            while (_shownOrder.Count > 400) _shown.Remove(_shownOrder.Dequeue());
        }

        void Update()
        {
            if (_held.Count == 0) return;
            float now = Time.unscaledTime;
            foreach (var m in _held.Where(kv => now - kv.Value > (_wait.TryGetValue(kv.Key, out var w) ? w : MaxWait)).Select(kv => kv.Key).ToList())
            {
                _held.Remove(m); _wait.Remove(m); Kept++;
                Released?.Invoke(m);
            }
        }

        void ReleaseAll()
        {
            foreach (var m in _held.Keys.ToList()) { _held.Remove(m); Released?.Invoke(m); }
            _wait.Clear();
            _queue.Clear();
            while (_reads.Count > 0) _reads.Dequeue().done(null);
        }

        void OnDestroy() { if (I == this) I = null; }
    }
}
