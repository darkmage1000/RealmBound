using System.IO;
using UnityEngine;

namespace RealmBound.Game.App
{
    /// <summary>Developer screenshot including the UI, rendered synchronously (works with an unfocused editor and in automated tests).</summary>
    public static class DevCapture
    {
        public static string Shot(string path, int w = 1600, int h = 900)
        {
            var cam = Camera.main;
            var canvas = GameApp.I.UiRoot.GetComponent<Canvas>();
            var oldMode = canvas.renderMode;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = cam.nearClipPlane + 0.05f;
            var rt = new RenderTexture(w, h, 24);
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = old;
            canvas.renderMode = oldMode;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
            return Path.GetFullPath(path);
        }
    }
}
