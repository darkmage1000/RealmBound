using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealmBound.Game.World
{
    /// <summary>Sun/moon cycle driven by simulation time (one realm day = one real hour), with fog and lamp lights.</summary>
    public class DayNight : MonoBehaviour
    {
        public Light Sun;
        public List<Light> NightLights = new List<Light>();
        public System.Func<float> DayFraction;   // 0..1
        Material _sky;
        public float Hour => (DayFraction?.Invoke() ?? 0.4f) * 24f;

        static readonly Gradient SunColor = Make(new[] { (0f, "#2a3a6a"), (0.23f, "#ff9a5a"), (0.3f, "#ffe2b8"), (0.5f, "#fff4e0"), (0.7f, "#ffe2b8"), (0.77f, "#ff8a4a"), (0.85f, "#2a3a6a"), (1f, "#2a3a6a") });
        static readonly Gradient Ambient = Make(new[] { (0f, "#2c3452"), (0.23f, "#5a4e5a"), (0.32f, "#6e7888"), (0.5f, "#7a8698"), (0.7f, "#6e7888"), (0.78f, "#634e4e"), (0.86f, "#2c3452"), (1f, "#2c3452") });
        static readonly Gradient Fog = Make(new[] { (0f, "#1a2238"), (0.24f, "#c89070"), (0.32f, "#a8bccf"), (0.5f, "#b0c6da"), (0.7f, "#a8bccf"), (0.77f, "#c07a5a"), (0.85f, "#1a2238"), (1f, "#1a2238") });

        static Gradient Make((float t, string c)[] keys)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[keys.Length];
            for (int i = 0; i < keys.Length; i++) ck[i] = new GradientColorKey(Render.MeshKit.Hex(keys[i].c), keys[i].t);
            g.SetKeys(ck, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return g;
        }

        void Start()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 120; RenderSettings.fogEndDistance = 380;
            RenderSettings.ambientMode = AmbientMode.Flat;
            var skyAsset = Resources.Load<Material>("Materials/RB_Sky");
            _sky = skyAsset != null ? new Material(skyAsset) : null;   // runtime copy: never edit the asset
            if (_sky == null) { var sh = Shader.Find("Skybox/Procedural"); if (sh != null) _sky = new Material(sh); }
            if (_sky != null) RenderSettings.skybox = _sky;
        }

        void Update()
        {
            float f = DayFraction?.Invoke() ?? 0.4f;
            float sunAngle = (f - 0.25f) * 360f;      // 06:00 sunrise
            if (Sun != null)
            {
                Sun.transform.rotation = Quaternion.Euler(sunAngle, -35f, 0);
                bool night = f < 0.24f || f > 0.78f;
                Sun.color = SunColor.Evaluate(f);
                Sun.intensity = night ? 0.4f : Mathf.Lerp(0.45f, 1.05f, Mathf.Sin(Mathf.Clamp01((f - 0.24f) / 0.54f) * Mathf.PI));
                if (night) Sun.transform.rotation = Quaternion.Euler(sunAngle + 180f, -35f, 0); // moonlight
            }
            RenderSettings.ambientLight = Ambient.Evaluate(f);
            RenderSettings.fogColor = Fog.Evaluate(f);
            if (_sky != null && _sky.HasProperty("_Exposure"))
            {
                _sky.SetFloat("_Exposure", Mathf.Lerp(0.15f, 1.2f, Mathf.Clamp01(Mathf.Sin(Mathf.Clamp01((f - 0.2f) / 0.62f) * Mathf.PI) * 1.4f)));
                if (_sky.HasProperty("_SkyTint")) _sky.SetColor("_SkyTint", Color.Lerp(Render.MeshKit.Hex("#4a6aa0"), Render.MeshKit.Hex("#8ab0e0"), Mathf.Clamp01(Mathf.Sin(f * Mathf.PI))));
            }
            float lamp = (f < 0.27f || f > 0.75f) ? 1.6f : 0f;
            foreach (var l in NightLights) if (l) l.intensity = Mathf.MoveTowards(l.intensity, lamp, Time.deltaTime);
        }
    }
}
