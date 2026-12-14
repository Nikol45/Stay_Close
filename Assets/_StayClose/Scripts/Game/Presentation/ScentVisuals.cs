using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace StayClose.Game.Presentation
{
    // restores previous material settings
    internal sealed class ScentHuntTint
    {
        private sealed class SavedTint
        {
            public Renderer Renderer;
            public int Index;
            public MaterialPropertyBlock Previous;
        }

        private readonly Renderer[] sources;
        private readonly List<SavedTint> saved = new List<SavedTint>();
        private bool active;

        public ScentHuntTint(Renderer[] sources) { this.sources = sources; }

        public void Show(Color color)
        {
            if (active)
                return;
            
            active = true;
            
            foreach (Renderer source in sources)
            {
                if (source == null)
                    continue;
                
                Material[] materials = source.sharedMaterials;
                
                for (int index = 0; index < materials.Length; index++)
                {
                    Material material = materials[index];
                    
                    if (material == null)
                        continue;
                    
                    string property = material.HasProperty("_BaseColor") ? "_BaseColor" :
                        (material.HasProperty("_Color") ? "_Color" : null);
                    
                    if (property == null)
                        continue;
                    
                    var previous = new MaterialPropertyBlock();
                    
                    source.GetPropertyBlock(previous, index);
                    
                    var applied = new MaterialPropertyBlock();
                    
                    source.GetPropertyBlock(applied, index);
                    
                    if (applied.isEmpty)
                        source.GetPropertyBlock(applied);
                    
                    applied.SetColor(property, color);
                    
                    saved.Add(new SavedTint { Renderer = source, Index = index, Previous = previous });
                    
                    source.SetPropertyBlock(applied, index);
                }
            }
        }

        public void Hide()
        {
            foreach (SavedTint entry in saved)
                if (entry.Renderer != null)
                    entry.Renderer.SetPropertyBlock(entry.Previous.isEmpty ? null : entry.Previous, entry.Index);
            
            saved.Clear();
            
            active = false;
        }
    }

    // uses separate mesh for outline
    internal sealed class ScentOutline : IDisposable
    {
        private sealed class Part
        {
            public Renderer Source;
            public Renderer Shell;
            public SkinnedMeshRenderer SourceSkin;
            public SkinnedMeshRenderer ShellSkin;
        }

        private readonly List<Part> parts = new List<Part>();
        private readonly MaterialPropertyBlock properties;

        public ScentOutline(Renderer[] sources, Material material)
        {
            properties = new MaterialPropertyBlock();
            
            foreach (Renderer source in sources)
            {
                if (source == null)
                    continue;
                
                var skin = source as SkinnedMeshRenderer;
                
                Mesh mesh = source switch
                {
                    SkinnedMeshRenderer skinned => skinned.sharedMesh,
                    MeshRenderer when source.TryGetComponent(out MeshFilter filter) => filter.sharedMesh,
                    _ => null
                };
                
                if (mesh == null)
                    continue;

                var obj = new GameObject("Scent Outline");
                obj.layer = source.gameObject.layer;
                obj.transform.SetParent(source.transform, false);
                
                Renderer shell;
                SkinnedMeshRenderer shellSkin = null;
                
                if (skin != null)
                {
                    shellSkin = obj.AddComponent<SkinnedMeshRenderer>();
                    shellSkin.sharedMesh = mesh;
                    shellSkin.bones = skin.bones;
                    
                    shellSkin.rootBone = skin.rootBone;
                    shellSkin.localBounds = skin.localBounds;
                    shellSkin.quality = skin.quality;
                    shellSkin.updateWhenOffscreen = skin.updateWhenOffscreen;
                    
                    shell = shellSkin;
                }
                else
                {
                    obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                    shell = obj.AddComponent<MeshRenderer>();
                }
                
                var materials = new Material[Mathf.Max(1, mesh.subMeshCount)];
                
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = material;
                
                shell.sharedMaterials = materials;
                shell.shadowCastingMode = ShadowCastingMode.Off;
                shell.receiveShadows = false;
                
                shell.lightProbeUsage = LightProbeUsage.Off;
                shell.reflectionProbeUsage = ReflectionProbeUsage.Off;
                shell.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                shell.renderingLayerMask = source.renderingLayerMask;
                shell.enabled = false;
                
                parts.Add(new Part { Source = source, Shell = shell, SourceSkin = skin, ShellSkin = shellSkin });
            }
        }

        public void Update(bool visible, Color color, float width, float alpha)
        {
            color.a *= Mathf.Clamp01(alpha);
            
            properties.SetColor("_OutlineColor", color);
            properties.SetFloat("_OutlineWidth", width);
            
            foreach (Part part in parts)
            {
                if (part.Shell == null)
                    continue;
                
                bool show = visible && part.Source != null && part.Source.enabled &&
                    part.Source.gameObject.activeInHierarchy;
                
                part.Shell.enabled = show;
                
                if (!show)
                    continue;
                
                if (part.SourceSkin != null && part.ShellSkin != null)
                {
                    Mesh mesh = part.SourceSkin.sharedMesh;
                    
                    if (mesh != part.ShellSkin.sharedMesh)
                        part.ShellSkin.sharedMesh = mesh;
                    
                    if (mesh != null)
                        for (int i = 0; i < mesh.blendShapeCount; i++)
                            part.ShellSkin.SetBlendShapeWeight(i, part.SourceSkin.GetBlendShapeWeight(i));
                }
                
                part.Shell.SetPropertyBlock(properties);
            }
        }

        public void Dispose()
        {
            foreach (Part part in parts)
                if (part.Shell != null)
                    UnityEngine.Object.Destroy(part.Shell.gameObject);
            
            parts.Clear();
        }
    }

    // limits number of tracks and keeps them in place
    internal sealed class ScentTrackPool : IDisposable
    {
        private sealed class Track
        {
            public ScentTarget Source;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock Properties;
            public Vector3 Position;
            public float CreatedAt;
            public bool Used;
            public uint Id;
        }

        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Material material;
        private static readonly int TrackColor = Shader.PropertyToID("_TrackColor");
        private static readonly int TrackStyle = Shader.PropertyToID("_TrackStyle");

        private readonly Track[] entries;
        private readonly Transform owner;
        private readonly float lifetime;
        private readonly ScentTrailGuide guide;
        private Track guidedTrack;
        private uint nextId;
        private uint guidedId;
        private float nextGuideSearch;
        private int nextSlot;
        private bool disposed;

        public bool IsValid => !disposed && root != null && mesh != null && material != null;

        public ScentTrackPool(Transform owner, Material material, int capacity, float lifetime)
        {
            this.owner = owner;
            this.material = material;
            this.lifetime = lifetime;
            
            entries = new Track[capacity];
            
            root = new GameObject("Scent Tracks (Runtime)");
            SceneManager.MoveGameObjectToScene(root, owner.gameObject.scene);
            guide = new ScentTrailGuide(root.transform, owner.gameObject.layer, material);
            
            mesh = new Mesh { name = "Scent Footprint Quad" };
            mesh.vertices = new[] {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
        }

        public void Add(ScentTarget source, Vector3 position, Vector3 normal, Vector3 forward, float size, float now, float radius)
        {
            if (!IsValid || source == null || !source.HasLiveTrailSource)
                return;

            int slot = FindSlot(position, now, radius);
            if (slot < 0) return;
            nextSlot = (slot + 1) % entries.Length;
            Track track = entries[slot];
            
            if (track == null || track.Renderer == null)
            {
                var obj = new GameObject("Prey Scent Track");
                
                obj.transform.SetParent(root.transform, false);
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                
                var renderer = obj.AddComponent<MeshRenderer>();
                
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                
                track = new Track { Renderer = renderer, Properties = new MaterialPropertyBlock() };
                
                entries[slot] = track;
            }

            track.Source = source;
            track.Id = ++nextId;
            track.Properties.SetFloat(TrackStyle, (float)source.TrackStyle);
            track.Position = position + normal * 0.015f;
            track.CreatedAt = now;
            track.Used = true;
            track.Renderer.enabled = false;
            track.Renderer.gameObject.layer = source.gameObject.layer;
            track.Renderer.transform.position = track.Position;
            
            // align track with surface of ground
            track.Renderer.transform.rotation = Quaternion.LookRotation(forward, normal);
            track.Renderer.transform.localScale = Vector3.one * size;
        }

        private int FindSlot(Vector3 position, float now, float radius)
        {
            Vector3 origin = owner.position;
            float inverseRadiusSquared = 1f / Mathf.Max(0.01f, radius * radius);
            float lowestPriority = RetentionCost(position, origin, inverseRadiusSquared, 0f);
            int replacement = -1;
            for (int i = 0; i < entries.Length; i++)
            {
                int index = (nextSlot + i) % entries.Length;
                Track track = entries[index];
                if (track == null || !track.Used || track.Renderer == null || now - track.CreatedAt >= lifetime)
                    return index;

                if (track == guidedTrack && track.Id == guidedId) continue;

                float cost = RetentionCost(track.Position, origin, inverseRadiusSquared, (now - track.CreatedAt) / lifetime);
                if (cost < lowestPriority) continue;
                lowestPriority = cost;
                replacement = index;
            }
            return replacement;
        }

        private static float RetentionCost(Vector3 position, Vector3 origin, float inverseRadiusSquared, float age)
        {
            float distance = (position - origin).sqrMagnitude * inverseRadiusSquared;
            // keep tracks inside scent range ahead of tracks outside it
            return distance + age + (distance > 1f ? 2f : 0f);
        }

        public void UpdateVisibility(float now, Vector3 origin, float radius, float alpha, float arrivalDistance)
        {
            if (!IsValid)
            {
                HideAll();
                return;
            }

            float radiusSquared = radius * radius;
            Camera camera = null;
            if (guidedTrack == null && now >= nextGuideSearch)
            {
                nextGuideSearch = now + 0.25f;
                camera = Camera.main;
            }

            Track candidate = null;
            float closestDistanceSquared = float.PositiveInfinity;
            
            foreach (Track track in entries)
            {
                if (track == null)
                    continue;
                
                if (track.Renderer == null)
                {
                    track.Used = false;
                    track.Source = null;
                    
                    continue;
                }
                
                float age = now - track.CreatedAt;
                
                if (!track.Used || age >= lifetime || track.Source == null || !track.Source.HasLiveTrailSource)
                {
                    track.Used = false;
                    track.Renderer.enabled = false;
                    
                    continue;
                }
                
                float distanceSquared = (track.Position - origin).sqrMagnitude;
                bool show = distanceSquared <= radiusSquared;
                track.Renderer.enabled = show;
                if (!show) continue;

                float freshness = 1f - age / lifetime;
                float fade = Mathf.Clamp01((lifetime - age) / Mathf.Min(2f, lifetime));
                Color cream = new Color(1f, 0.90f, 0.68f, alpha * fade * Mathf.Lerp(0.30f, 1f, freshness));
                track.Properties.SetColor(TrackColor, cream);
                track.Renderer.SetPropertyBlock(track.Properties);

                if (camera == null || fade < 1f || distanceSquared >= closestDistanceSquared
                    || !guide.IsVisible(camera, origin, track.Position))
                    continue;

                closestDistanceSquared = distanceSquared;
                candidate = track;
            }

            if (candidate != null)
            {
                guidedTrack = candidate;
                guidedId = candidate.Id;
            }

            if (guidedTrack == null) return;
            Vector3 offset = guidedTrack.Position - origin;
            if (!guidedTrack.Used || guidedTrack.Id != guidedId || offset.sqrMagnitude > radiusSquared
                || offset.sqrMagnitude <= arrivalDistance * arrivalDistance)
            {
                guidedTrack = null;
                nextGuideSearch = float.PositiveInfinity;
                guide.Stop();
                return;
            }

            guide.Emit(now, origin, guidedTrack.Position, alpha);
        }

        public void ResetGuide()
        {
            guidedTrack = null;
            nextGuideSearch = 0f;
            guide.Stop();
        }

        public void RemoveSource(ScentTarget source)
        {
            foreach (Track track in entries)
                if (track != null && track.Source == source)
                {
                    track.Used = false;
                    
                    if (track.Renderer != null)
                        track.Renderer.enabled = false;
                    
                    track.Source = null;
                }
        }

        public void HideAll()
        {
            ResetGuide();
            foreach (Track track in entries)
                if (track != null && track.Renderer != null)
                    track.Renderer.enabled = false;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            
            disposed = true;
            
            HideAll();
            guide.Dispose();

            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i] != null)
                {
                    entries[i].Used = false;
                    entries[i].Source = null;
                    entries[i].Renderer = null;
                }
                
                entries[i] = null;
            }
            
            if (root != null) UnityEngine.Object.Destroy(root);
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
        }
    }

    internal sealed class ScentTrailGuide : IDisposable
    {
        private const float HoverHeight = 0.22f;
        private const float EmissionInterval = 0.11f;
        private static readonly int DustMode = Shader.PropertyToID("_DustMode");
        private readonly Transform parent;
        private readonly Material trackMaterial;
        private readonly int surfaceMask;
        private ParticleSystem emitter;
        private Material dustMaterial;
        private float nextEmission;
        private float phase;

        public ScentTrailGuide(Transform parent, int playerLayer, Material trackMaterial)
        {
            this.parent = parent;
            this.trackMaterial = trackMaterial;
            surfaceMask = Physics.DefaultRaycastLayers & ~(1 << playerLayer);
        }

        public bool IsVisible(Camera camera, Vector3 origin, Vector3 target)
        {
            Vector3 point = target + Vector3.up * 0.06f;
            Vector3 view = camera.WorldToViewportPoint(point);
            return view.z > camera.nearClipPlane && view.z < camera.farClipPlane
                && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f
                && !Physics.Linecast(camera.transform.position, point, surfaceMask, QueryTriggerInteraction.Ignore)
                && HasClearPath(origin, target);
        }

        public void Emit(float now, Vector3 origin, Vector3 target, float alpha)
        {
            if (now < nextEmission) return;
            nextEmission = now + EmissionInterval;

            Vector3 forward = target - origin;
            forward.y = 0f;
            float distance = forward.magnitude;
            if (distance < 0.9f || !HasClearPath(origin, target))
            {
                Stop();
                return;
            }

            forward /= distance;
            phase = Mathf.Repeat(phase + 0.618f, 1f);
            float back = Mathf.Lerp(0.35f, Mathf.Min(3f, distance - 0.55f), phase);
            Vector3 point = Vector3.Lerp(target, origin, back / distance);
            if (!Physics.Raycast(point + Vector3.up * 0.5f, Vector3.down, out RaycastHit ground,
                1f, surfaceMask, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.45f)
                return;

            EnsureEmitter();
            if (!emitter.isPlaying) emitter.Play(false);

            const float duration = 0.78f;
            Vector3 drift = Vector3.ProjectOnPlane(forward, ground.normal).normalized;
            var dust = new ParticleSystem.EmitParams
            {
                position = ground.point + Vector3.up * HoverHeight,
                velocity = drift * Mathf.Min(1.2f, (back - 0.05f) / duration) + Vector3.up * 0.1f,
                startSize = Mathf.Lerp(0.075f, 0.14f, phase),
                startLifetime = duration,
                startColor = new Color(1f, 0.82f, 0.53f, 0.75f * alpha)
            };
            emitter.Emit(dust, 1);
        }

        private bool HasClearPath(Vector3 origin, Vector3 target) =>
            !Physics.Linecast(origin + Vector3.up * HoverHeight, target + Vector3.up * HoverHeight,
                surfaceMask, QueryTriggerInteraction.Ignore);

        private void EnsureEmitter()
        {
            if (emitter != null) return;

            var visual = new GameObject("Scent Trail Dust");
            visual.SetActive(false);
            visual.transform.SetParent(parent, false);

            emitter = visual.AddComponent<ParticleSystem>();
            var main = emitter.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 16;
            var emission = emitter.emission;
            emission.enabled = false;
            var shape = emitter.shape;
            shape.enabled = false;

            var fade = emitter.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            dustMaterial = new Material(trackMaterial) { name = "Scent Trail Dust (Runtime)" };
            dustMaterial.SetFloat(DustMode, 1f);
            var renderer = visual.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = dustMaterial;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
            });
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            visual.SetActive(true);
        }

        public void Stop()
        {
            if (emitter != null && emitter.isPlaying)
                emitter.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void Dispose()
        {
            if (dustMaterial != null) UnityEngine.Object.Destroy(dustMaterial);
        }
    }

}