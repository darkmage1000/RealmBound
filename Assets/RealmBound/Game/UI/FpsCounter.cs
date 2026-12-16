using RealmBound.Game.App;
using UnityEngine;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// A small frame-rate readout at the top centre of the screen, switched on in Settings ("Frame rate counter").
    /// Shows frames a second and the average frame time over the last half second, and the slowest frame in the
    /// last two seconds (a stutter shows there even when the average looks fine). Drawn with IMGUI so it works in
    /// the launcher and in the world alike, inside the phone's safe area.
    /// </summary>
    public class FpsCounter : MonoBehaviour
    {
        float _sum, _worst, _worstShown, _worstReset; int _frames; float _next;
        string _text = "";
        GUIStyle _style; Texture2D _back;

        void Update()
        {
            if (!GameSettings.ShowFps) { _frames = 0; _sum = 0; return; }
            Tick(Time.unscaledDeltaTime, Time.unscaledTime);
        }

        /// <summary>Counts one frame of dt seconds at time now; returns the text to show.</summary>
        public string Tick(float dt, float now)
        {
            _sum += dt; _frames++;
            _worst = Mathf.Max(_worst, dt);
            if (now >= _worstReset) { _worstShown = _worst; _worst = 0; _worstReset = now + 2f; }
            if (now >= _next && _frames > 0)
            {
                float avg = _sum / _frames;
                _text = $"{1f / avg:0} fps · {avg * 1000f:0.0} ms · slowest {Mathf.Max(_worstShown, _worst) * 1000f:0} ms";
                _sum = 0; _frames = 0; _next = now + 0.5f;
            }
            return _text;
        }

        void OnGUI()
        {
            if (!GameSettings.ShowFps || _text.Length == 0) return;
            if (_style == null)
            {
                _back = new Texture2D(1, 1); _back.SetPixel(0, 0, new Color(0, 0, 0, 0.55f)); _back.Apply();
                _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _style.normal.textColor = Color.white;
                _style.normal.background = _back;
            }
            var safe = Screen.safeArea;
            int size = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(Screen.width, Screen.height) / 42f * GameSettings.UiScale), 11, 40);
            _style.fontSize = size;
            var content = new GUIContent(_text);
            var wh = _style.CalcSize(content);
            float w = wh.x + size, h = wh.y + size * 0.3f;
            // GUI space has y down from the top; safeArea has y up from the bottom
            float top = Screen.height - safe.yMax + 4f;
            GUI.depth = -1000;
            GUI.Label(new Rect(safe.x + (safe.width - w) / 2f, top, w, h), content, _style);
        }

        void OnDestroy() { if (_back) Destroy(_back); }
    }
}
