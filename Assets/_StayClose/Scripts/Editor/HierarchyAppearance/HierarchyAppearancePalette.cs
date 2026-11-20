using UnityEditor;
using UnityEngine;

namespace StayClose.EditorTools.HierarchyAppearance
{
    internal static class HierarchyAppearancePalette
    {
        internal static readonly string[] ColorNames =
        { "Sivá", "Červená", "Oranžová", "Žltá", "Svetlozelená", "Zelená", "Tyrkysová", "Cyan", "Modrá", "Fialová", "Purpurová", "Ružová" };
        internal static readonly Color[] Colors =
        {
            Hex(0x9099A5), Hex(0xE77676), Hex(0xE7A06A), Hex(0xDBC46B), Hex(0xB1CD79), Hex(0x79BA8B),
            Hex(0x65B8A6), Hex(0x73BECC), Hex(0x7A9FDE), Hex(0xA18AD4), Hex(0xC185BD), Hex(0xDC96B4)
        };

        internal sealed class Icon
        {
            internal readonly string key;
            internal readonly string name;
            internal readonly System.Type type;
            internal Icon(string key, string name, System.Type type = null) { this.key = key; this.name = name; this.type = type; }
        }

        internal static readonly Icon[] Icons =
        {
            // general editor/game systems first, project-specific symbols last
            new Icon("Camera Icon", "Kamera", typeof(Camera)),
            new Icon("Canvas Icon", "UI", typeof(Canvas)),
            new Icon("Light Icon", "Osvetlenie", typeof(Light)),
            new Icon("AudioSource Icon", "SFX", typeof(AudioSource)),
            new Icon("AudioClip Icon", "Hudba", typeof(AudioClip)),
            new Icon("ParticleSystem Icon", "VFX", typeof(ParticleSystem)),
            new Icon("Animator Icon", "Animácie", typeof(Animator)),
            new Icon("Folder Icon", "Skupina / priečinok"),
            new Icon("SceneAsset Icon", "Mapa / scéna", typeof(SceneAsset)),
            new Icon("SettingsIcon", "Nastavenia"),
            new Icon("NavMeshAgent Icon", "Navigácia / AI", typeof(UnityEngine.AI.NavMeshAgent)),
            new Icon("StayClose/Time", "Čas / deň a noc"),
            new Icon("StayClose/Save", "Uloženie hry"),
            new Icon("StayClose/Weather", "Počasie"),
            new Icon("StayClose/Building", "Budovy"),
            new Icon("Terrain Icon", "Terén", typeof(Terrain)),
            new Icon("StayClose/Forest", "Les"),
            new Icon("StayClose/Tree", "Stromy"),
            new Icon("StayClose/Leaf", "Vegetácia"),
            new Icon("StayClose/Rock", "Skaly"),
            new Icon("StayClose/Water", "Voda"),
            new Icon("Avatar Icon", "NPC", typeof(Avatar)),
            new Icon("StayClose/Interact", "Interakcia"),
            new Icon("StayClose/Inventory", "Inventár"),
            new Icon("StayClose/Materials", "Materiály"),
            new Icon("StayClose/Upgrade", "Vylepšenia"),
            new Icon("StayClose/Health", "Zdravie"),
            new Icon("StayClose/Stamina", "Výdrž"),
            new Icon("StayClose/Checkpoint", "Checkpoint"),
            new Icon("StayClose/Quest", "Úlohy"),
            new Icon("StayClose/Story", "Príbeh"),
            new Icon("StayClose/Food", "Potrava"),
            new Icon("StayClose/Paw", "Zvieratá"),
            new Icon("StayClose/Trap", "Pasce"),
            new Icon("StayClose/Stealth", "Stealth"),
            new Icon("StayClose/Scent", "Čuch"),
            new Icon("StayClose/Hunter", "Poľovník"),
            new Icon("StayClose/Den", "Brloh"),
            new Icon("StayClose/Fox", "Líška"),
            new Icon("StayClose/Cub", "Mláďa")
        };

        private static readonly System.Collections.Generic.Dictionary<string, Texture2D> textures =
            new System.Collections.Generic.Dictionary<string, Texture2D>();
        private static bool dark;

        static HierarchyAppearancePalette()
        {
            AssemblyReloadEvents.beforeAssemblyReload += ClearTextures;
            EditorApplication.quitting += ClearTextures;
        }

        internal static Texture Texture(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (dark != EditorGUIUtility.isProSkin) { ClearTextures(); dark = EditorGUIUtility.isProSkin; }
            if (textures.TryGetValue(key, out var cached)) return cached;
            if (key.StartsWith("StayClose/", System.StringComparison.Ordinal))
            {
                var custom = HierarchyAppearanceSymbols.Create(key.Substring(10));
                if (custom != null) { textures[key] = custom; return custom; }
            }
            // findTexture does not emit console errors for unavailable optional icon names
            var result = dark ? EditorGUIUtility.FindTexture("d_" + key) : null;
            if (result == null) result = EditorGUIUtility.FindTexture(key);
            if (result == null)
                foreach (var icon in Icons)
                    if (icon.key == key && icon.type != null) { result = AssetPreview.GetMiniTypeThumbnail(icon.type); break; }
            if (result == null) result = AssetPreview.GetMiniTypeThumbnail(typeof(GameObject));
            // keep old stored Unity icon keys working even when they are no longer in the palette
            var white = MakeWhite(result);
            textures[key] = white;
            return white;
        }

        private static Texture2D MakeWhite(Texture source)
        {
            if (source == null) return null;
            var previous = RenderTexture.active;
            var buffer = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true)
            { name = "StayClose white " + source.name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            try
            {
                // editor textures need not be CPU-readable; sample a copy without touching Unity's assets
                Graphics.Blit(source, buffer);
                RenderTexture.active = buffer;
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                var pixels = copy.GetPixels();
                var brightest = 0f;
                foreach (var pixel in pixels)
                    if (pixel.a > .05f) brightest = Mathf.Max(brightest, pixel.grayscale);
                for (var i = 0; i < pixels.Length; i++)
                {
                    // white RGB throughout. Transfer tonal detail into coverage rather than flattening
                    // coloured interiors into one solid silhouette; transparent pixels stay transparent
                    var detail = brightest > .001f ? .35f + .65f * Mathf.Clamp01(pixels[i].grayscale / brightest) : 1f;
                    pixels[i] = new Color(1, 1, 1, pixels[i].a * detail);
                }
                copy.SetPixels(pixels);
                copy.Apply(false, false);
                return copy;
            }
            catch
            {
                Object.DestroyImmediate(copy);
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(buffer);
            }
        }

        private static void ClearTextures()
        {
            foreach (var texture in textures.Values)
                if (texture != null) Object.DestroyImmediate(texture);
            textures.Clear();
        }

        internal static string IconName(string key)
        {
            if (string.IsNullOrEmpty(key)) return "Predvolená";
            foreach (var icon in Icons) if (icon.key == key) return icon.name;
            return key;
        }

        internal static Color Tint(Color color, bool selected)
        {
            float backgroundAlpha = EditorGUIUtility.isProSkin ? 0.18f : 0.13f;
            color.a = selected ? 0.065f : backgroundAlpha;
            return color;
        }

        private static Color Hex(uint rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
    }
}
