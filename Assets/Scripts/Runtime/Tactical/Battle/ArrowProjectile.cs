using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Lightweight visual volley of arrows arcing between Archer squad and target.
    /// </summary>
    public class ArrowProjectile : MonoBehaviour
    {
        private Vector2 _start;
        private Vector2 _end;
        private float _elapsed;
        private float _duration = 0.45f;
        private bool _visibleInFoW;
        private readonly SpriteRenderer[] _arrows = new SpriteRenderer[3];
        private readonly Vector2[] _offsets =
        {
            new Vector2(0f, 0f),
            new Vector2(-0.55f, 0.35f),
            new Vector2(0.45f, -0.35f)
        };

        public void Initialize(Vector2 start, Vector2 end, bool visibleInFoW)
        {
            _start = start;
            _end = end;
            _visibleInFoW = visibleInFoW;

            Sprite spr = ProceduralArt.GetArrowStreakSprite();
            Vector2 dir = (end - start).normalized;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

            for (int i = 0; i < _arrows.Length; i++)
            {
                GameObject go = new GameObject($"Arrow_{i}");
                go.transform.SetParent(transform, false);
                go.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                go.transform.localScale = new Vector3(1.1f, 0.65f, 1f);

                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = spr;
                sr.color = new Color(0.95f, 0.90f, 0.72f, 0.95f);
                sr.sortingOrder = 30;
                _arrows[i] = sr;
            }

            UpdateVisual(0f);
        }

        public bool Tick(float dt, BattleManager mgr)
        {
            _elapsed += dt;
            float t = Mathf.Clamp01(_elapsed / _duration);
            UpdateVisual(t, mgr != null && mgr.RevealAll);
            return _elapsed >= _duration;
        }

        private void UpdateVisual(float t, bool revealAll = false)
        {
            bool show = _visibleInFoW || revealAll;
            Vector2 basePos = Vector2.Lerp(_start, _end, t);
            float arcLift = Mathf.Sin(t * Mathf.PI) * 2.2f;

            for (int i = 0; i < _arrows.Length; i++)
            {
                if (_arrows[i] == null) continue;
                _arrows[i].enabled = show;
                Vector2 p = basePos + _offsets[i] + new Vector2(0f, arcLift);
                _arrows[i].transform.position = new Vector3(p.x, p.y, -0.5f);
            }
        }
    }
}
