using UnityEngine;

namespace RoadOfTheOldKing.World
{
    // A one-shot pixel effect made in PixelLab's VFX tool (user, 23 Nov: leaves from a cut bush, dust from a dodge or a
    // landing, chips from split stone). Its frames play once where it is called, sorted with the world by their pivot,
    // then the object removes itself. Presentation only: it never touches gameplay.
    [CreateAssetMenu(menuName = "Road of the Old King/Sprite Burst")]
    public sealed class SpriteBurst : ScriptableObject
    {
        [Tooltip("Played once, in order. Each frame's pivot is the effect's anchor (the ground point for dust and debris).")]
        public Sprite[] frames;
        [Min(1f)] public float framesPerSecond = 14f;
        public string sortingLayer = "Player";
        public int sortingOrder;
        [Tooltip("Below 1 draws the effect a touch see-through (the hero's dust, user, 29 Nov).")]
        [Range(0f, 1f)] public float opacity = 1f;
        [Tooltip("The last frames thin out in an ordered dither instead of drawing solid, like the swing smear. Needs Read/Write on the frames; otherwise they draw solid.")]
        [Min(0)] public int ditherFrames;

        // A 4x4 ordered dither: a pixel stays where the frame's density beats its cell's threshold.
        private static readonly float[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
        [System.NonSerialized] private Sprite[] dithered;

        // The frame to show: the source art, or for the last `ditherFrames` a copy that keeps fewer pixels each frame.
        internal Sprite Frame(int index)
        {
            int fromEnd = frames.Length - index;
            if (ditherFrames <= 0 || fromEnd > ditherFrames || frames[index] == null) return frames[index];
            if (dithered == null || dithered.Length != frames.Length) dithered = new Sprite[frames.Length];
            if (dithered[index] == null) dithered[index] = Dither(frames[index], (float)fromEnd / (ditherFrames + 1)) ?? frames[index];
            return dithered[index];
        }

        private static Sprite Dither(Sprite source, float density)
        {
            var texture = source.texture;
            if (texture == null || !texture.isReadable) return null;
            var rect = source.rect;
            int w = (int)rect.width, h = (int)rect.height;
            var pixels = texture.GetPixels((int)rect.x, (int)rect.y, w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (Bayer[(y & 3) * 4 + (x & 3)] >= density * 16f) pixels[y * w + x].a = 0f;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = source.name + " (dither)", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            copy.SetPixels(pixels);
            copy.Apply(false, true);
            return Sprite.Create(copy, new Rect(0, 0, w, h), new Vector2(source.pivot.x / w, source.pivot.y / h),
                source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        }

        public void Play(Vector3 position, bool flipX = false)
        {
            if (frames == null || frames.Length == 0) return;
            var go = new GameObject(name);
            go.transform.position = position;
            go.AddComponent<SpriteBurstPlayer>().Begin(this, flipX);
        }
    }
}
