using System;
using System.IO;
using StayClose.Game.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace StayClose.Game.Save
{
    internal static class SavePreview
    {
        internal static string ImagePath(string saveFile) =>
            Path.Combine(Application.persistentDataPath, Path.ChangeExtension(Path.GetFileName(saveFile), ".jpg"));
        internal static string DenImagePath => ImagePath("menu-den.json");

        internal static void Delete(string saveFile)
        {
            try { File.Delete(ImagePath(saveFile)); }
            catch (Exception error) { Debug.LogWarning("Save preview could not be removed: " + error.Message); }
        }

        internal static void Copy(string source, string destination)
        {
            try
            {
                if (File.Exists(ImagePath(source))) File.Copy(ImagePath(source), ImagePath(destination), true);
                else Delete(destination);
            }
            catch (Exception error) { Debug.LogWarning("Save preview could not be copied: " + error.Message); }
        }

        internal static bool Capture(Camera camera, SavePreviewData view, string saveFile)
        {
            if (camera == null || view == null) return false;
            int width = Mathf.Clamp(camera.pixelWidth, 1, 1280);
            int height = Mathf.Max(1, Mathf.RoundToInt(width / camera.aspect));
            RenderTexture target = null;
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            float fieldOfView = camera.fieldOfView;
            PlayerCamera controller = camera.GetComponent<PlayerCamera>();
            Texture2D pixels = null;
            try
            {
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                controller?.SetPreviewCapture(true);
                camera.transform.SetPositionAndRotation(view.position, view.rotation);
                camera.fieldOfView = view.fieldOfView;
                if (GraphicsSettings.currentRenderPipeline != null)
                {
                    var request = new RenderPipeline.StandardRequest { destination = target };
                    if (!RenderPipeline.SupportsRenderRequest(camera, request))
                        throw new NotSupportedException("The render pipeline does not support camera snapshots.");
                    RenderPipeline.SubmitRenderRequest(camera, request);
                }
                else
                {
                    camera.targetTexture = target;
                    camera.Render();
                }
                RenderTexture.active = target;
                pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                string path = ImagePath(saveFile);
                Directory.CreateDirectory(Application.persistentDataPath);
                File.WriteAllBytes(path + ".tmp", pixels.EncodeToJPG(85));
                if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
                else File.Move(path + ".tmp", path);
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("Save preview could not be captured: " + error.Message);
                return false;
            }
            finally
            {
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.fieldOfView = fieldOfView;
                camera.targetTexture = previousTarget;
                controller?.SetPreviewCapture(false);
                RenderTexture.active = previousActive;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }
    }
}
