using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RoadOfTheOldKing.World
{
    // Visual-only wind (user, 18 Nov: "tree sway and occasional visual-only wind"). When the breeze's slow swell crests
    // over a tree (the swell TreeWind.shader sways its crown with), a few leaves lift off the crown and drift east on the
    // breeze, falling and fluttering, then thin out in the dust's ordered dither. Only trees on screen shed leaves, and none
    // with Reduce motion on. Presentation only; nothing is saved.
    public static class WindLeaves
    {
        private const string TreeShader = "RoadOfTheOldKing/TreeWind";
        private const float CrestFrom = 1.28f;          // the swell runs 0.55..1.45; leaves only near its crest
        private const float LeavesPerSecond = .22f;     // per tree on screen, at the crest
        private const int MaxLeaves = 96;
        private const int Order = 120;                  // above crowns and roofs (Player 10..100), under the combat guides
        private const float Opacity = .9f;
        // The crowns' own greens (Meadow leaflight, grass, leafshade).
        private static readonly Color32[] Greens =
            { new Color32(150, 175, 135, 255), new Color32(112, 146, 118, 255), new Color32(82, 116, 90, 255) };

        private static readonly List<SpriteRenderer> Trees = new List<SpriteRenderer>();
        private static readonly List<Bounds> Crowns = new List<Bounds>();   // trees never move: measured once per scan

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() { Trees.Clear(); Crowns.Clear(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var host = new GameObject("Wind leaves") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(host);
            host.AddComponent<Driver>();
        }

        private static void Scan()
        {
            Trees.Clear();
            Crowns.Clear();
            foreach (var renderer in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                var material = renderer.sharedMaterial;
                if (material == null || material.shader == null || material.shader.name != TreeShader) continue;
                Trees.Add(renderer);
                Crowns.Add(renderer.bounds);
            }
        }

        private sealed class Driver : MonoBehaviour
        {
            private ParticleSystem leaves;
            private Texture2D sheet;
            private int scanAt;

            private void Awake()
            {
                leaves = CreateSystem();
                scanAt = Time.frameCount + 2;            // after every object's Start
                SceneManager.sceneLoaded += Loaded;
            }

            private void OnDestroy()
            {
                SceneManager.sceneLoaded -= Loaded;
                if (sheet != null) Destroy(sheet);
            }

            private void Loaded(Scene scene, LoadSceneMode mode)
            {
                scanAt = Time.frameCount + 2;
                if (leaves != null) leaves.Clear();
            }

            private void Update()
            {
                if (scanAt > 0 && Time.frameCount >= scanAt) { scanAt = 0; Scan(); }
                float dt = Time.deltaTime;
                var view = Camera.main;
                if (dt <= 0f || Trees.Count == 0 || view == null || UI.FeedbackSettings.ReduceMotion) return;
                float time = Time.time;                                // URP's _Time.y, the shader's clock
                float halfHeight = view.orthographicSize, halfWidth = halfHeight * view.aspect;
                Vector2 centre = view.transform.position;
                for (int i = 0; i < Crowns.Count; i++)
                {
                    // On screen by arithmetic alone: no engine call for the many trees out of view.
                    var bounds = Crowns[i];
                    if (bounds.max.x < centre.x - halfWidth || bounds.min.x > centre.x + halfWidth ||
                        bounds.max.y < centre.y - halfHeight || bounds.min.y > centre.y + halfHeight) continue;
                    var tree = Trees[i];
                    if (tree == null || !tree.enabled) continue;
                    float swell = 1f + .45f * Mathf.Sin(time * .37f - bounds.min.x * .11f + 1.7f);
                    float crest = Mathf.InverseLerp(CrestFrom, 1.45f, swell);
                    if (crest <= 0f || Random.value > crest * LeavesPerSecond * dt) continue;
                    Emit(bounds);
                }
            }

            // From the upper crown, away from its edges, carried east and a little up before it starts to fall.
            private void Emit(Bounds crown)
            {
                var color = Greens[Random.Range(0, Greens.Length)];
                color.a = (byte)(255 * Opacity);
                leaves.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(
                        Random.Range(crown.min.x + crown.size.x * .2f, crown.max.x - crown.size.x * .2f),
                        Random.Range(crown.min.y + crown.size.y * .55f, crown.min.y + crown.size.y * .88f), 0f),
                    velocity = new Vector3(Random.Range(.9f, 1.7f), Random.Range(-.1f, .35f), 0f),
                    startLifetime = Random.Range(2.4f, 3.6f),
                    startSize = 2f / 16f,
                    startColor = color,
                    rotation = 0f
                }, 1);
            }

            private ParticleSystem CreateSystem()
            {
                var child = new GameObject("Leaves");
                child.transform.SetParent(transform, false);
                var system = child.AddComponent<ParticleSystem>();
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = system.main;
                main.playOnAwake = false; main.loop = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = MaxLeaves; main.startSpeed = 0f;
                main.gravityModifier = .05f;                         // falls about a crown's height over its life
                var emission = system.emission; emission.enabled = false;
                var shape = system.shape; shape.enabled = false;
                var flutter = system.noise; flutter.enabled = true;  // a leaf's wandering on the air
                flutter.strength = .6f; flutter.frequency = .9f; flutter.scrollSpeed = .6f; flutter.damping = true;
                flutter.quality = ParticleSystemNoiseQuality.Low;
                // Two pixels square; thickens in from a single pixel, holds, then thins away (the dust's dither).
                var dither = system.textureSheetAnimation; dither.enabled = true;
                dither.mode = ParticleSystemAnimationMode.Grid;
                dither.numTilesX = 4; dither.numTilesY = 1;
                dither.animation = ParticleSystemAnimationType.WholeSheet;
                dither.frameOverTime = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, .76f), new Keyframe(.05f, .5f), new Keyframe(.1f, 0f), new Keyframe(.7f, 0f),
                    new Keyframe(.78f, .3f), new Keyframe(.88f, .55f), new Keyframe(.95f, .8f), new Keyframe(1f, .99f)));
                var renderer = child.GetComponent<ParticleSystemRenderer>();
                var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                if (pipeline != null && pipeline.default2DMaterial != null) renderer.sharedMaterial = pipeline.default2DMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.sortingLayerName = "Player";
                renderer.sortingOrder = Order;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                sheet = DitherSheet();
                var properties = new MaterialPropertyBlock();
                properties.SetTexture("_MainTex", sheet);
                renderer.SetPropertyBlock(properties);
                system.Play();
                return system;
            }

            // Frames of a 2x2 leaf side by side: 4, 3, 2 and 1 pixels, each a subset of the last.
            private static Texture2D DitherSheet()
            {
                int[] rank = { 0, 2, 3, 1 };                         // row-major from the top; 0 lasts longest
                int[] counts = { 4, 3, 2, 1 };
                var texture = new Texture2D(8, 2, TextureFormat.RGBA32, false)
                {
                    name = "Wind leaf dither", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                };
                var pixels = new Color32[16];
                for (int frame = 0; frame < 4; frame++)
                    for (int y = 0; y < 2; y++)
                        for (int x = 0; x < 2; x++)
                            if (rank[(1 - y) * 2 + x] < counts[frame]) pixels[y * 8 + frame * 2 + x] = new Color32(255, 255, 255, 255);
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                return texture;
            }
        }
    }
}
