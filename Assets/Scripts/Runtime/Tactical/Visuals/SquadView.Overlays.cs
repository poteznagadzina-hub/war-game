using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public partial class SquadView
    {
        private LineRenderer _hqLinkLine;
        private LineRenderer _frontArcLine;
        private LineRenderer _leftFlankArcLine;
        private LineRenderer _rightFlankArcLine;
        private LineRenderer _rearArcLine;
        private SpriteRenderer _arrivalPulseRenderer;

        private struct FloatingTagInstance
        {
            public GameObject go;
            public TextMesh mesh;
            public Color baseColor;
            public float spawnUnscaledTime;
            public float startY;
            public float duration;
        }

        private readonly List<FloatingTagInstance> _floatingTags = new List<FloatingTagInstance>(4);
        private float _lastConsumedPulseTime = -10f;
        private float _activePulseStart = -10f;

        private void CreateReadabilityOverlays(Squad squad)
        {
            // Faint subtle HQ link line on select (distance = courier travel time)
            _hqLinkLine = CreateSimpleLine("HQLinkLine", 0.08f, 17, false);
            _hqLinkLine.material = ProceduralArt.GetSolidLineMaterial();
            _hqLinkLine.enabled = false;

            // Directional Front / Flank / Rear arcs matching Squad.ClassifyImpactArc (+/-55, 55-130, >130)
            float arcRadius = Mathf.Max(squad.Archetype.width, squad.Archetype.depth) * 0.72f + 0.9f;
            _frontArcLine = CreateArcLine("FrontArc", -55f, 55f, arcRadius, new Color(0.38f, 0.88f, 0.56f, 0.58f), 0.11f, 18);
            _leftFlankArcLine = CreateArcLine("LeftFlankArc", 55f, 130f, arcRadius, new Color(0.96f, 0.78f, 0.28f, 0.58f), 0.11f, 18);
            _rightFlankArcLine = CreateArcLine("RightFlankArc", -130f, -55f, arcRadius, new Color(0.96f, 0.78f, 0.28f, 0.58f), 0.11f, 18);
            _rearArcLine = CreateArcLine("RearArc", 130f, 230f, arcRadius, new Color(0.95f, 0.34f, 0.28f, 0.62f), 0.11f, 18);

            // Brief subtle courier arrival pulse ring
            GameObject pulseGo = new GameObject("OrderArrivalPulse");
            pulseGo.transform.SetParent(transform, false);
            pulseGo.transform.localPosition = new Vector3(0f, 0f, -0.05f);
            _arrivalPulseRenderer = pulseGo.AddComponent<SpriteRenderer>();
            _arrivalPulseRenderer.sprite = ProceduralArt.GetPulseRingSprite();
            _arrivalPulseRenderer.color = new Color(1f, 0.90f, 0.42f, 0f);
            _arrivalPulseRenderer.sortingOrder = 21;
            _arrivalPulseRenderer.enabled = false;
        }

        private LineRenderer CreateSimpleLine(string name, float width, int sortOrder, bool loop)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sortingOrder = sortOrder;
            lr.enabled = false;
            return lr;
        }

        private LineRenderer CreateArcLine(string name, float startDeg, float endDeg, float radius, Color color, float width, int sortOrder)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_counterPivot, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.material = ProceduralArt.GetSolidLineMaterial();
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.sortingOrder = sortOrder;

            const int segments = 12;
            lr.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float rad = Mathf.Lerp(startDeg, endDeg, t) * Mathf.Deg2Rad;
                lr.SetPosition(i, new Vector3(Mathf.Cos(rad) * radius, Mathf.Sin(rad) * radius, -0.02f));
            }
            lr.enabled = false;
            return lr;
        }

        private void ApplyOrderLineStyle(LineRenderer lr, bool dashed)
        {
            if (lr == null) return;
            if (dashed)
            {
                lr.material = ProceduralArt.GetDashedLineMaterial();
                lr.textureMode = LineTextureMode.Tile;
                lr.textureScale = new Vector2(0.85f, 1f);
            }
            else
            {
                lr.material = ProceduralArt.GetSolidLineMaterial();
                lr.textureMode = LineTextureMode.Stretch;
                lr.textureScale = Vector2.one;
            }
        }

        private void RefreshReadabilityOverlays(Squad squad, bool isSelected, bool isVisible, BattleManager mgr)
        {
            bool showArcs = isSelected && isVisible && squad.IsAlive;
            if (_frontArcLine != null) _frontArcLine.enabled = showArcs;
            if (_leftFlankArcLine != null) _leftFlankArcLine.enabled = showArcs;
            if (_rightFlankArcLine != null) _rightFlankArcLine.enabled = showArcs;
            if (_rearArcLine != null) _rearArcLine.enabled = showArcs;

            // HQ link line for selected non-Commander friendly squad
            if (_hqLinkLine != null)
            {
                bool showHqLink = isSelected && isVisible && mgr != null &&
                                  squad.Faction == Faction.Player &&
                                  squad.Archetype.unitType != UnitType.Commander &&
                                  (mgr.Phase == BattlePhase.Battle || mgr.Phase == BattlePhase.Deployment);
                Squad cmd = showHqLink ? mgr.GetCommander(Faction.Player) : null;
                if (cmd != null && cmd.IsAlive && cmd.State != SquadState.Routing)
                {
                    _hqLinkLine.enabled = true;
                    _hqLinkLine.positionCount = 2;
                    Color linkCol = new Color(0.95f, 0.88f, 0.56f, 0.22f);
                    _hqLinkLine.startColor = linkCol;
                    _hqLinkLine.endColor = linkCol;
                    _hqLinkLine.SetPosition(0, new Vector3(cmd.Position.x, cmd.Position.y, -0.04f));
                    _hqLinkLine.SetPosition(1, new Vector3(squad.Position.x, squad.Position.y, -0.04f));
                }
                else
                {
                    _hqLinkLine.enabled = false;
                }
            }

            // Arrival pulse ring animation
            if (squad.OrderArrivalPulseTime > _lastConsumedPulseTime)
            {
                _lastConsumedPulseTime = squad.OrderArrivalPulseTime;
                _activePulseStart = Time.unscaledTime;
            }
            UpdateArrivalPulse(squad);

            // Drain throttled floating combat tags when live-visible
            if (isVisible)
            {
                while (squad.PendingCombatTags.Count > 0)
                {
                    SpawnFloatingCombatTag(squad, squad.PendingCombatTags.Dequeue());
                }
            }
            else
            {
                squad.PendingCombatTags.Clear();
            }

            UpdateFloatingCombatTags();
        }

        private void HideReadabilityOverlays()
        {
            if (_hqLinkLine != null) _hqLinkLine.enabled = false;
            if (_frontArcLine != null) _frontArcLine.enabled = false;
            if (_leftFlankArcLine != null) _leftFlankArcLine.enabled = false;
            if (_rightFlankArcLine != null) _rightFlankArcLine.enabled = false;
            if (_rearArcLine != null) _rearArcLine.enabled = false;
            if (_arrivalPulseRenderer != null) _arrivalPulseRenderer.enabled = false;
        }

        private void UpdateArrivalPulse(Squad squad)
        {
            if (_arrivalPulseRenderer == null) return;
            const float pulseDuration = 0.60f;
            float elapsed = Time.unscaledTime - _activePulseStart;
            if (elapsed < 0f || elapsed > pulseDuration)
            {
                _arrivalPulseRenderer.enabled = false;
                return;
            }

            float t = elapsed / pulseDuration;
            float baseSize = Mathf.Max(squad.Archetype.width, squad.Archetype.depth) * 0.65f + 0.6f;
            float scale = Mathf.Lerp(baseSize * 0.85f, baseSize * 1.95f, t);
            _arrivalPulseRenderer.enabled = true;
            _arrivalPulseRenderer.transform.localScale = new Vector3(scale, scale, 1f);
            _arrivalPulseRenderer.color = new Color(1.0f, 0.92f, 0.42f, (1f - t) * 0.78f);
        }

        private void SpawnFloatingCombatTag(Squad squad, Squad.CombatTagKind kind)
        {
            if (_floatingTags.Count >= 4)
            {
                if (_floatingTags[0].go != null) Destroy(_floatingTags[0].go);
                _floatingTags.RemoveAt(0);
            }

            string label;
            Color col;
            switch (kind)
            {
                case Squad.CombatTagKind.Flanked:
                    label = "FLANKED!";
                    col = new Color(1f, 0.56f, 0.24f, 1f);
                    break;
                case Squad.CombatTagKind.HighGround:
                    label = "HIGH GROUND";
                    col = new Color(0.56f, 0.96f, 0.62f, 1f);
                    break;
                case Squad.CombatTagKind.Wavering:
                    label = "WAVERING";
                    col = new Color(0.98f, 0.82f, 0.28f, 1f);
                    break;
                default:
                    label = "ROUTING";
                    col = new Color(1f, 0.30f, 0.26f, 1f);
                    break;
            }

            float baseBarY = Mathf.Max(squad.Archetype.width, squad.Archetype.depth) * 0.45f + 1.95f + (_floatingTags.Count * 0.55f);
            GameObject go = new GameObject($"CombatTag_{label}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, baseBarY, -0.25f);
            go.transform.localScale = new Vector3(0.15f, 0.15f, 1f);

            TextMesh mesh = go.AddComponent<TextMesh>();
            mesh.font = ProceduralArt.GetGameFont();
            mesh.text = label;
            mesh.fontSize = 36;
            mesh.fontStyle = FontStyle.Bold;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = col;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mesh.font.material;
            mr.sortingOrder = 30;

            _floatingTags.Add(new FloatingTagInstance
            {
                go = go,
                mesh = mesh,
                baseColor = col,
                spawnUnscaledTime = Time.unscaledTime,
                startY = baseBarY,
                duration = 1.4f
            });
        }

        private void UpdateFloatingCombatTags()
        {
            for (int i = _floatingTags.Count - 1; i >= 0; i--)
            {
                FloatingTagInstance tag = _floatingTags[i];
                float elapsed = Time.unscaledTime - tag.spawnUnscaledTime;
                if (tag.go == null || elapsed >= tag.duration)
                {
                    if (tag.go != null) Destroy(tag.go);
                    _floatingTags.RemoveAt(i);
                    continue;
                }

                float t = Mathf.Clamp01(elapsed / tag.duration);
                tag.go.transform.localPosition = new Vector3(0f, tag.startY + t * 1.35f, -0.25f);
                if (tag.mesh != null)
                {
                    Color c = tag.baseColor;
                    c.a = t < 0.6f ? 1f : Mathf.Clamp01(1f - (t - 0.6f) / 0.4f);
                    tag.mesh.color = c;
                }
            }
        }
    }
}
