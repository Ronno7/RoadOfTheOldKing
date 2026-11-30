using UnityEngine;
using UnityEngine.Tilemaps;

namespace RoadOfTheOldKing.World
{
    // A prop's place in depth (Depth): on the Standing layer at its ground line, so it draws in front of everything
    // standing farther north and behind everything farther south, the hero included, wherever he is (user, 23 Nov: "go
    // with codex's cleaner long term approach"; the hero-relative orders before it left every tie to the renderer). The
    // ground line is its pivot or groundAnchor; the slot comes from its x. Set once, and again only if the prop moves.
    // A tilemap of standing tiles (the Tutorial's low stone walls) is drawn tile by tile in play, each tile on its own row:
    // a low wall, seen from above, is one tile deep everywhere. The map keeps its tiles for painting, collision and the
    // shadow bake. A groundAnchor instead fixes one line for a whole map: a prefab's overhead half (the stone bridge's
    // near rail). Bushes and trees are prefabs, each placed by its own pivot (29 Nov: the painted ones were rebuilt).
    [DisallowMultipleComponent, DefaultExecutionOrder(900)]
    public sealed class WorldPropDepth : MonoBehaviour
    {
        [SerializeField] private Transform groundAnchor;
        [Tooltip("Never moves (trees): placed once at Start, then switched off, so thousands of them cost nothing per frame.")]
        [SerializeField] private bool staysPut;
        private Renderer body;

        private void Start()
        {
            body = GetComponent<Renderer>();
            if (body == null) { enabled = false; return; }
            var tiles = body is TilemapRenderer ? GetComponent<Tilemap>() : null;
            if (tiles != null && groundAnchor == null) { SplitTiles(tiles); enabled = false; return; }
            Place();
            if (staysPut) enabled = false;
        }

        // Only a prop that moved (a recoil, a sinking gate leaf) is placed again.
        private void LateUpdate()
        {
            if (!transform.hasChanged && (groundAnchor == null || !groundAnchor.hasChanged)) return;
            Place();
        }

        private void Place()
        {
            transform.hasChanged = false;
            if (groundAnchor != null) groundAnchor.hasChanged = false;
            float ground = groundAnchor != null ? groundAnchor.position.y : transform.position.y;
            float x = body is TilemapRenderer ? body.bounds.center.x : (groundAnchor != null ? groundAnchor : transform).position.x;
            Depth.Apply(body, ground, Depth.SlotAt(x));
            // Props' art objects are mostly named Art: tell them apart by the prop and its sprite.
            string key = (transform.parent != null ? transform.parent.name : name) +
                (body is SpriteRenderer art && art.sprite != null ? art.sprite.name : "");
            Depth.Settle(transform, x, key);
        }

        // One sprite per tile, placed and drawn as the map draws it, at the depth of its own row's middle, where its
        // collision sits.
        private void SplitTiles(Tilemap tiles)
        {
            var map = (TilemapRenderer)body;
            var root = new GameObject(name + " (drawn per tile)").transform;
            root.SetParent(transform, false);
            foreach (var cell in tiles.cellBounds.allPositionsWithin)
            {
                var sprite = tiles.GetSprite(cell);
                if (sprite == null) continue;
                var middle = tiles.CellToWorld(cell) + (Vector3)tiles.cellSize * .5f;
                var place = tiles.transform.localToWorldMatrix
                    * Matrix4x4.Translate(tiles.CellToLocal(cell) + tiles.tileAnchor) * tiles.GetTransformMatrix(cell);
                var tile = new GameObject(sprite.name).transform;
                tile.SetParent(root, false);
                tile.SetPositionAndRotation(new Vector3(place.m03, place.m13, 0f), place.rotation);
                tile.localScale = place.lossyScale;
                var renderer = tile.gameObject.AddComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.color = tiles.color * tiles.GetColor(cell);
                renderer.sharedMaterial = map.sharedMaterial;
                renderer.maskInteraction = map.maskInteraction;
                Depth.Apply(renderer, middle.y, Depth.SlotAt(middle.x));
                Depth.Settle(tile, middle.x, name);
            }
            map.enabled = false;
        }
    }
}
