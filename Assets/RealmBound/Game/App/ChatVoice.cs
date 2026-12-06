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
        readonly Queue<(ChatMessage m, string prompt, string speaker)> _queue = new Queue<(ChatMessage, string, string)>();
        bool _busy;

        const string SystemPrompt =
            "You reword chat messages in an online fantasy game, in the player's own style. " +
            "Keep the exact meaning: the same errand, question, offer or claim. Copy every name and number exactly. " +
            "Never add items, places, prices, numbers, people, events or feelings. Keep questions as questions. " +
            "Never answer the message. Reply with only the reworded message: one short line, no quotes.";

        // worked examples, given to the model as earlier turns of the conversation (small models copy these far better than rules)
        static readonly string[][] Examples =
        {
            new[] { "Style: casual, lowercase, slang | Message: I'm heading to the bank now.", "omw to the bank rn" },
            new[] { "Style: polite, full sentences | Message: selling Iron ore 40 each", "I'm selling Iron ore at 40 each, if anyone needs some." },
            new[] { "Style: terse | Message: hey, how's it going?", "hey. how goes?" },
            new[] { "Style: boastful | Message: just got 30 Fishing", "just got 30 Fishing, too easy" },
            new[] { "Style: friendly, jokey | Message: anyone know where to find Coal?", "anyone know where to find Coal? asking for a friend lol" },
            new[] { "Style: grumpy, short | Message: Silverpine Wood has good willow trees.", "Silverpine Wood. good willow trees. go there." },
            new[] { "Style: polite, full sentences | Message: nice, see you around", "Nice, I'll see you around." },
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
            _agent.temperature = 0.4f;               // low: stay close to the original line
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
            _llm = null; _agent = null; _busy = false; _queue.Clear();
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
                case State.Ready: return $"On. Replies to you and nearby chat are reworded on this device ({Reworded} reworded, {Kept} kept as written).";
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
            v._held[m] = Time.unscaledTime;
            v._queue.Enqueue((m, Prompt(m, who), who.Name));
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

        // Only the line itself goes to the model, never what it answers: given the question, a small model answers it
        // itself and promises things the speaker never agreed to.
        static string Prompt(ChatMessage m, Adventurer who) => Line(Persona(who), m.Text);

        static string Line(string style, string text, string ctx = "") => $"Style: {style}{ctx} | Message: {text}";

        static string Persona(Adventurer a)
        {
            var bits = new List<string>();
            var c = a.Chat; var p = a.P;
            if (c.Formal) bits.Add("polite, full sentences");
            else if (c.Lowercase || c.Abbreviations) bits.Add("casual, lowercase, slang");
            if (c.Humor > 0.6f) bits.Add("jokey");
            if (p.Sociability > 0.7f) bits.Add("friendly");
            else if (p.Sociability < 0.3f) bits.Add("terse");
            if (p.Competitiveness > 0.7f) bits.Add("boastful");
            if (p.FrustrationTolerance < 0.3f) bits.Add("grumpy");
            if (c.ShortMessages && !bits.Contains("terse")) bits.Add("short");
            if (bits.Count == 0) bits.Add("relaxed");
            return string.Join(", ", bits);
        }

        /// <summary>Put the worked examples in the agent's history (the agent clears its history while it starts up, so this runs before each request).</summary>
        async System.Threading.Tasks.Task Prime()
        {
            var inner = _agent.llmAgent;
            if (inner != null && inner.GetHistory().Count == Examples.Length * 2) return;
            await _agent.ClearHistory();
            foreach (var ex in Examples) { await _agent.AddUserMessage(ex[0]); await _agent.AddAssistantMessage(ex[1]); }
        }

        async void Pump()
        {
            if (_busy || _agent == null) return;
            while (_queue.Count > 0 && !_held.ContainsKey(_queue.Peek().m)) _queue.Dequeue();   // timed out while waiting
            if (_queue.Count == 0) return;
            var job = _queue.Dequeue();
            _busy = true;
            string reply = null;
            try { await Prime(); reply = await _agent.Chat(job.prompt, null, null, false); }
            catch (Exception e) { Debug.LogWarning("[chat voice] " + e.Message); }
            _busy = false;
            if (this == null) return;
            if (_held.Remove(job.m))
            {
                var line = ChatRewriteCheck.Clean(reply, job.speaker);
                string why = null;
                if (_check != null && _check.Accept(job.m.Text, line, out why)) { Remember(job.m, line); Reworded++; }
                else { Kept++; if (Debug.isDebugBuild) Debug.Log($"[chat voice] kept \"{job.m.Text}\" ({why ?? "no reply"}): \"{line}\""); }
                Released?.Invoke(job.m);
            }
            if (Status == State.Ready) Pump();
        }

        /// <summary>Development check: reword one line for a described speaker, and say whether the guard lets it through.</summary>
        public async System.Threading.Tasks.Task<string> Try(Simulation sim, string persona, string text)
        {
            if (_agent == null) return "not ready";
            if (_checkFor != sim) { _check = new ChatRewriteCheck(sim.Db, sim.State.Adventurers.Select(a => a.Name)); _checkFor = sim; }
            var t0 = Time.realtimeSinceStartup;
            await Prime();
            var raw = await _agent.Chat(Line(persona, text), null, null, false);
            var line = ChatRewriteCheck.Clean(raw, "Tester");
            bool ok = _check.Accept(text, line, out var why);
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
            foreach (var m in _held.Where(kv => now - kv.Value > MaxWait).Select(kv => kv.Key).ToList())
            {
                _held.Remove(m); Kept++;
                Released?.Invoke(m);
            }
        }

        void ReleaseAll()
        {
            foreach (var m in _held.Keys.ToList()) { _held.Remove(m); Released?.Invoke(m); }
            _queue.Clear();
        }

        void OnDestroy() { if (I == this) I = null; }
    }
}
