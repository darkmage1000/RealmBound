using RealmBound.Game.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RealmBound.Game.Player
{
    /// <summary>Third-person orbit camera: middle-drag / arrows / Q-E to rotate, wheel or pinch to zoom, two-finger drag on touch.</summary>
    public class CameraRig : MonoBehaviour
    {
        public Transform Target;
        public WorldLayout Layout;
        public float Yaw = 35f, Pitch = 42f, Distance = 16f;
        public float MinDist = 4f, MaxDist = 42f;
        float _yawV, _pitchV, _dist;
        Camera _cam;
        public static bool PointerOverUi;
        Vector2 _lastPinchMid; float _lastPinch;

        void Start() { _cam = GetComponent<Camera>(); _dist = Distance; }

        void LateUpdate()
        {
            if (Target == null) return;
            var kb = Keyboard.current; var mouse = Mouse.current; float dt = Time.unscaledDeltaTime;
            bool typing = UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject != null
                          && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>() != null;
            if (kb != null && !typing)
            {
                if (kb.leftArrowKey.isPressed || kb.qKey.isPressed) Yaw += 90 * dt;
                if (kb.rightArrowKey.isPressed || kb.eKey.isPressed) Yaw -= 90 * dt;
                if (kb.upArrowKey.isPressed) Pitch += 60 * dt;
                if (kb.downArrowKey.isPressed) Pitch -= 60 * dt;
                if (kb.pageUpKey.isPressed) Distance -= 15 * dt;
                if (kb.pageDownKey.isPressed) Distance += 15 * dt;
            }
            if (mouse != null)
            {
                if (mouse.middleButton.isPressed) { var d = mouse.delta.ReadValue(); Yaw += d.x * 0.3f; Pitch -= d.y * 0.25f; }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f && !PointerOverUi) Distance *= scroll > 0 ? 0.88f : 1.12f;
            }
            var ts = Touchscreen.current;
            if (ts != null)
            {
                int active = 0; Vector2 p0 = default, p1 = default;
                foreach (var t in ts.touches) { if (!t.press.isPressed) continue; if (active == 0) p0 = t.position.ReadValue(); else if (active == 1) p1 = t.position.ReadValue(); active++; }
                if (active >= 2)
                {
                    float pinch = Vector2.Distance(p0, p1); var mid = (p0 + p1) / 2;
                    if (_lastPinch > 0)
                    {
                        Distance *= Mathf.Clamp(_lastPinch / Mathf.Max(1, pinch), 0.9f, 1.1f);
                        var md = mid - _lastPinchMid; Yaw += md.x * 0.25f; Pitch -= md.y * 0.15f;
                    }
                    _lastPinch = pinch; _lastPinchMid = mid;
                }
                else _lastPinch = 0;
            }
            Pitch = Mathf.Clamp(Pitch, 12f, 80f);
            Distance = Mathf.Clamp(Distance, MinDist, MaxDist);
            _dist = Mathf.Lerp(_dist, Distance, 1 - Mathf.Exp(-dt * 10));
            var rot = Quaternion.Euler(Pitch, Yaw, 0);
            var focus = Target.position + Vector3.up * 1.5f;
            var pos = focus - rot * Vector3.forward * _dist;
            if (Layout != null)
            {
                bool outside = !Layout.Bounds.Contains(new Vector2(pos.x, pos.z));   // dungeons are built outside the overworld
                float ground = (outside ? Target.position.y : Layout.Sample(pos.x, pos.z)) + 0.8f;
                if (pos.y < ground) pos.y = ground;
            }
            transform.position = pos;
            transform.rotation = Quaternion.LookRotation(focus - pos);
        }
    }
}
