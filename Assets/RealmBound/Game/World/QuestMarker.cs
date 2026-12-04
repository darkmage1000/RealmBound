using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Sim;
using RealmBound.Game.App;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// The mark above an NPC's head: a gold "!" when they have a quest you can start, a blue "!" for a contract on offer,
    /// a grey "!" for a quest you can't start yet, and a yellow "?" when your current quest step is with them.
    /// </summary>
    public class QuestMarker : MonoBehaviour
    {
        public string NpcId;
        TextMesh _mark;
        float _next;

        public static void Attach(Transform rig, string npcId, Vector3 headPos)
        {
            var m = rig.gameObject.AddComponent<QuestMarker>();
            m.NpcId = npcId;
            m._mark = WorldBuilder.Label("", headPos + Vector3.up * 0.55f, 1.6f, rig);
            m._mark.fontStyle = FontStyle.Bold;
        }

        void Update()
        {
            if (Time.unscaledTime < _next || _mark == null) return;
            _next = Time.unscaledTime + 0.5f + (NpcId.Length % 5) * 0.05f;
            var sim = GameApp.I != null ? GameApp.I.Sim : null;
            var h = sim?.Human;
            if (h == null) { _mark.text = ""; return; }
            string text = ""; Color col = Color.white; int best = 0;
            foreach (var q in sim.Db.QuestList)
            {
                var st = sim.Quests.Status(h, q.Id);
                int rank = 0; string t = null; Color c = Color.white;
                if (st == QuestStatus.InProgress)
                {
                    var step = sim.Quests.CurrentStep(h, q.Id);
                    if (step != null && step.Npc == NpcId && step.Kind != QuestStepKind.Kill) { rank = 4; t = "?"; c = new Color(1f, 0.9f, 0.25f); }
                }
                else if (st == QuestStatus.NotStarted && q.StartNpc == NpcId)
                {
                    bool ok = sim.Quests.MeetsRequirements(h, q, out _);
                    if (ok && !q.Repeatable) { rank = 3; t = "!"; c = new Color(1f, 0.8f, 0.1f); }
                    else if (ok) { rank = 2; t = "!"; c = new Color(0.4f, 0.75f, 1f); }
                    else if (!q.Repeatable) { rank = 1; t = "!"; c = new Color(0.55f, 0.55f, 0.55f); }
                }
                if (rank > best) { best = rank; text = t; col = c; }
            }
            _mark.text = text; _mark.color = col;
        }
    }
}
