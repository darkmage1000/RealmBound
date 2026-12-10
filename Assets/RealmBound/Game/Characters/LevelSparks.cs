using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.Characters
{
    /// <summary>
    /// A small burst of glowing sparks spiralling up round someone who just gained a skill level, with a ring of light at their feet,
    /// so you can see it happen to the adventurers around you as well as to yourself. Lasts under two seconds, then tidies itself away.
    /// </summary>
    public class LevelSparks : MonoBehaviour
    {
        const int Count = 18;
        const float Life = 1.7f;
        Transform[] _sparks, _ringBits; float[] _angle, _radius, _rise, _spin, _delay; Transform _ring;
        const int RingBits = 14;
        float _t;

        public static void Burst(Transform who, Color tint)
        {
            if (!who) return;
            var go = new GameObject("level sparks");
            go.transform.SetParent(who, false);
            go.AddComponent<LevelSparks>().Init(tint);
        }

        void Init(Color tint)
        {
            var gold = new Color(1f, 0.84f, 0.32f);
            var bright = Color.Lerp(tint, Color.white, 0.35f);
            var goldMesh = MeshKit.Box(gold); var tintMesh = MeshKit.Box(bright);
            var goldMat = MeshKit.Glow(gold); var tintMat = MeshKit.Glow(bright);
            _sparks = new Transform[Count]; _angle = new float[Count]; _radius = new float[Count]; _rise = new float[Count]; _spin = new float[Count]; _delay = new float[Count];
            for (int i = 0; i < Count; i++)
            {
                bool g = i % 3 != 0;
                var p = MeshKit.Part("spark", transform, g ? goldMesh : tintMesh, Vector3.zero, Vector3.zero, Quaternion.Euler(45, 0, 45), g ? goldMat : tintMat);
                p.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _sparks[i] = p.transform;
                _angle[i] = i * Mathf.PI * 2 / Count + Random.Range(-0.2f, 0.2f);
                _radius[i] = Random.Range(0.32f, 0.48f);
                _rise[i] = Random.Range(1.1f, 1.9f);
                _spin[i] = Random.Range(2.2f, 3.4f);
                _delay[i] = Random.Range(0f, 0.35f);
            }
            _ring = new GameObject("ring").transform; _ring.SetParent(transform, false);
            _ringBits = new Transform[RingBits];
            for (int i = 0; i < RingBits; i++)
            {
                var p = MeshKit.Part("ring spark", _ring, goldMesh, Vector3.zero, Vector3.zero, Quaternion.Euler(45, 0, 45), goldMat);
                p.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _ringBits[i] = p.transform;
            }
        }

        void Update()
        {
            _t += Time.deltaTime;
            if (_t >= Life) { Destroy(gameObject); return; }
            for (int i = 0; i < Count; i++)
            {
                float t = Mathf.Clamp01((_t - _delay[i]) / (Life - _delay[i]));
                if (t <= 0) continue;
                float a = _angle[i] + t * _spin[i] * Mathf.PI;
                float r = _radius[i] * (1f - 0.45f * t);
                _sparks[i].localPosition = new Vector3(Mathf.Cos(a) * r, 0.15f + t * _rise[i] * 1.2f, Mathf.Sin(a) * r);
                float s = 0.075f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.15f)) * (0.8f + 0.4f * Mathf.Abs(Mathf.Sin(_t * 18f + i)));   // twinkle
                _sparks[i].localScale = Vector3.one * s;
                _sparks[i].localRotation = Quaternion.Euler(45, _t * 360f, 45);
            }
            // a ring of sparks at their feet that spreads out and fades
            float rt = Mathf.Clamp01(_t / 0.8f);
            for (int i = 0; i < RingBits; i++)
            {
                float a = i * Mathf.PI * 2 / RingBits + _t * 1.5f, r = 0.25f + rt * 0.55f;
                _ringBits[i].localPosition = new Vector3(Mathf.Cos(a) * r, 0.06f, Mathf.Sin(a) * r);
                _ringBits[i].localScale = Vector3.one * 0.05f * (1f - rt);
            }
        }
    }
}
