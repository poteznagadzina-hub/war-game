using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Renders cartographic world-space place-name labels (battle title, river, woods, hills,
    /// crossings, compass cardinal, and scale bar) using the medieval display font with
    /// collision avoidance and a subtle parchment halo for readability over contours and hachures.
    /// </summary>
    public class MapLabelsView : MonoBehaviour
    {
        private static readonly Color InkColor = new Color(0.21f, 0.14f, 0.08f, 0.88f);
        private static readonly Color SubtitleInk = new Color(0.27f, 0.19f, 0.11f, 0.78f);
        private static readonly Color RiverInk = new Color(0.16f, 0.23f, 0.30f, 0.86f);
        private static readonly Color ParchmentHalo = new Color(0.92f, 0.86f, 0.70f, 0.58f);

        private Font _font;
        private readonly List<GameObject> _labelObjects = new List<GameObject>();
        private readonly List<Rect> _placedRects = new List<Rect>();

        public void Initialize(Font labelFont)
        {
            _font = labelFont != null ? labelFont : ProceduralArt.GetGameFont();
        }

        public void Rebuild(MapLayout layout)
        {
            Clear();
            if (layout == null) return;
            if (_font == null) _font = ProceduralArt.GetGameFont();

            float mw = BattlefieldMap.MapWidth;
            float mh = BattlefieldMap.MapHeight;

            // 1. Title cartouche & seed subtitle in the top margin
            float titleHeight = Mathf.Min(2.05f, 29f / Mathf.Max(13f, layout.Title.Length * 0.52f));
            CreateLabel("Title", layout.Title, new Vector2(mw * 0.5f, mh + 4.60f), titleHeight, 0f, InkColor, withHalo: false);
            string subtitle = !string.IsNullOrEmpty(layout.TerrainSubtitle)
                ? layout.TerrainSubtitle
                : MapLayout.GetArchetypeDisplayName(layout.Archetype);
            CreateLabel("Subtitle", $"Field No. {layout.Seed}  \u2014  {subtitle}", new Vector2(mw * 0.5f, mh + 1.85f), 0.78f, 0f, SubtitleInk, withHalo: false);

            // 2. Compass rose 'N' & scale bar caption
            CreateLabel("CompassN", "N", new Vector2(mw - 6.0f, 4.8f + 3.4f + 0.92f), 0.98f, 0f, InkColor, withHalo: false);
            CreateLabel("ScaleCaption", "0      5     10     15     20 paces", new Vector2(16.0f, -2.25f), 0.72f, 0f, SubtitleInk, withHalo: false);

            // Reserve compass rose corner so place labels never overlap it
            _placedRects.Add(new Rect(mw - 10.5f, 0.5f, 9.5f, 9.5f));

            // 3. River label placed along the clearest gap between crossings (only when map has a river)
            if (layout.HasRiver)
            {
                PlaceRiverLabel(layout);
            }

            // 3b. Lake labels
            for (int i = 0; i < layout.Lakes.Count; i++)
            {
                Lake l = layout.Lakes[i];
                Vector2[] cands =
                {
                    new Vector2(0f, 0f),
                    new Vector2(0f, -(l.ry + 1.25f)),
                    new Vector2(0f, l.ry + 1.25f),
                    new Vector2(l.rx + 2.0f, 0f),
                    new Vector2(-(l.rx + 2.0f), 0f)
                };
                TryPlaceLabel($"Lake_{i}", l.name, l.center, 1.05f, cands, RiverInk, layout, avoidForests: true);
            }

            // 3c. Sea / Bay / Great Mere label
            if (layout.HasSea && !string.IsNullOrEmpty(layout.Sea.name))
            {
                string seaText = SpaceLetters(layout.Sea.name);
                Vector2 anchor = new Vector2(
                    Mathf.Clamp(layout.Sea.labelPos.x, 14f, mw - 18f),
                    Mathf.Clamp(layout.Sea.labelPos.y, 5f, mh - 5f));
                Vector2[] seaCands =
                {
                    Vector2.zero,
                    new Vector2(0f, -3.5f),
                    new Vector2(0f, 3.5f),
                    new Vector2(-8f, 0f),
                    new Vector2(8f, 0f)
                };
                Vector2 chosenPos = anchor;
                for (int s = 0; s < seaCands.Length; s++)
                {
                    Vector2 cand = new Vector2(Mathf.Clamp(anchor.x + seaCands[s].x, 12f, mw - 16f), Mathf.Clamp(anchor.y + seaCands[s].y, 5f, mh - 5f));
                    if (layout.SeaSignedDistance(cand) <= -1.2f)
                    {
                        chosenPos = cand;
                        break;
                    }
                }
                CreateLabel("SeaName", seaText, chosenPos, 1.38f, 0f, RiverInk, withHalo: true);
            }

            // 4. Crossing labels
            for (int i = 0; i < layout.Crossings.Count; i++)
            {
                Crossing cr = layout.Crossings[i];
                Vector2[] cands =
                {
                    new Vector2(8.0f, 3.7f),
                    new Vector2(-8.0f, 3.7f),
                    new Vector2(8.0f, -3.7f),
                    new Vector2(-8.0f, -3.7f),
                    new Vector2(9.5f, 0.0f),
                    new Vector2(-9.5f, 0.0f)
                };
                TryPlaceLabel($"Crossing_{i}", cr.name, cr.center, 0.88f, cands, InkColor, layout, avoidForests: true);
            }

            // 5. Forest labels (placed just outside the northern/southern edge of each wood)
            for (int i = 0; i < layout.Forests.Count; i++)
            {
                Forest f = layout.Forests[i];
                float pad = f.radius + 1.45f;
                Vector2[] cands =
                {
                    new Vector2(0f, pad),
                    new Vector2(0f, -pad),
                    new Vector2(pad + 2.2f, 0f),
                    new Vector2(-(pad + 2.2f), 0f),
                    new Vector2(pad * 0.8f, pad * 0.8f),
                    new Vector2(-pad * 0.8f, -pad * 0.8f)
                };
                TryPlaceLabel($"Forest_{i}", f.name, f.center, 1.00f, cands, InkColor, layout, avoidForests: false);
            }

            // 6. Hill labels (prefer smooth summit plateau where hachures stop, or just outside foot)
            for (int i = 0; i < layout.Hills.Count; i++)
            {
                Hill h = layout.Hills[i];
                Vector2[] cands =
                {
                    new Vector2(0f, 0f),
                    new Vector2(0f, -(h.ry + 1.05f)),
                    new Vector2(0f, h.ry + 1.05f),
                    new Vector2(0f, -h.ry * 0.55f),
                    new Vector2(h.rx * 0.7f, -1.0f),
                    new Vector2(-h.rx * 0.7f, -1.0f)
                };
                TryPlaceLabel($"Hill_{i}", h.name, h.center, 0.98f, cands, InkColor, layout, avoidForests: true);
            }
        }

        private void PlaceRiverLabel(MapLayout layout)
        {
            string spaced = SpaceLetters(layout.RiverName);
            const float size = 1.22f;
            float labelLen = spaced.Length * size * 0.42f;

            if (layout.RiverPath == null || layout.RiverPath.Count < 6)
                return;

            int n = layout.RiverPath.Count;
            var bestCandidates = new List<(int idx, float minCrossDist)>();
            for (int i = 5; i < n - 5; i++)
            {
                Vector2 pt = layout.RiverPath[i];
                if (pt.x < 7f || pt.x > BattlefieldMap.MapWidth - 7f || pt.y < 6f || pt.y > BattlefieldMap.MapHeight - 6f)
                    continue;
                float minD = 99f;
                for (int c = 0; c < layout.Crossings.Count; c++)
                {
                    float d = Vector2.Distance(pt, layout.Crossings[c].center);
                    if (d < minD) minD = d;
                }
                if (layout.TributaryPaths != null)
                {
                    for (int t = 0; t < layout.TributaryPaths.Count; t++)
                    {
                        var tp = layout.TributaryPaths[t];
                        if (tp != null && tp.Count > 0)
                        {
                            float dj = Vector2.Distance(pt, tp[0]);
                            if (dj < minD) minD = dj;
                        }
                    }
                }
                if (minD >= 5.5f)
                    bestCandidates.Add((i, minD));
            }
            bestCandidates.Sort((a, b) => b.minCrossDist.CompareTo(a.minCrossDist));

            float[] bankSigns = { -1f, 1f };
            for (int c = 0; c < bestCandidates.Count; c++)
            {
                int idx = bestCandidates[c].idx;
                Vector2 pt = layout.RiverPath[idx];
                Vector2 dir = (layout.RiverPath[Mathf.Min(n - 1, idx + 2)] - layout.RiverPath[Mathf.Max(0, idx - 2)]).normalized;
                Vector2 nrm = new Vector2(-dir.y, dir.x);
                float hw = idx < layout.RiverWidths.Count ? layout.RiverWidths[idx] : 2.0f;

                float angDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                if (angDeg > 88f) angDeg -= 180f;
                else if (angDeg < -88f) angDeg += 180f;

                foreach (float sign in bankSigns)
                {
                    Vector2 pos = pt + nrm * (sign * (hw + 1.85f));
                    bool clear = true;
                    for (int s = -2; s <= 2; s++)
                    {
                        Vector2 sp = pos + dir * (s * labelLen * 0.22f);
                        if (sp.x < 2f || sp.x > BattlefieldMap.MapWidth - 2f ||
                            sp.y < 2f || sp.y > BattlefieldMap.MapHeight - 2f ||
                            layout.ForestField(sp, out _) < 1.10f)
                        {
                            clear = false;
                            break;
                        }
                    }

                    Rect approxBox = new Rect(pos.x - 1.5f, pos.y - 1.5f, 3.0f, 3.0f);
                    if (clear && !OverlapsPlaced(approxBox))
                    {
                        _placedRects.Add(approxBox);
                        CreateLabel("RiverName", spaced, pos, size, angDeg, RiverInk, withHalo: true);
                        return;
                    }
                }
            }

            if (bestCandidates.Count > 0)
            {
                int idx = bestCandidates[0].idx;
                Vector2 pt = layout.RiverPath[idx];
                Vector2 dir = (layout.RiverPath[Mathf.Min(n - 1, idx + 2)] - layout.RiverPath[Mathf.Max(0, idx - 2)]).normalized;
                Vector2 nrm = new Vector2(-dir.y, dir.x);
                float hw = idx < layout.RiverWidths.Count ? layout.RiverWidths[idx] : 2.0f;
                float angDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                if (angDeg > 88f) angDeg -= 180f;
                else if (angDeg < -88f) angDeg += 180f;
                CreateLabel("RiverName", spaced, pt - nrm * (hw + 1.85f), size, angDeg, RiverInk, withHalo: true);
            }
        }

        private void TryPlaceLabel(string objName, string text, Vector2 anchor, float worldHeight,
            Vector2[] offsets, Color color, MapLayout layout, bool avoidForests)
        {
            float w = text.Length * worldHeight * 0.50f + 0.6f;
            float h = worldHeight * 1.25f;

            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 pos = anchor + offsets[i];
                Rect r = new Rect(pos.x - w * 0.5f, pos.y - h * 0.5f, w, h);
                if (r.xMin < 1.2f || r.xMax > BattlefieldMap.MapWidth - 1.2f ||
                    r.yMin < 1.2f || r.yMax > BattlefieldMap.MapHeight - 1.2f)
                    continue;
                if (OverlapsPlaced(r)) continue;

                if (avoidForests)
                {
                    if (layout.ForestField(pos, out _) < 1.05f ||
                        layout.ForestField(new Vector2(r.xMin, pos.y), out _) < 1.02f ||
                        layout.ForestField(new Vector2(r.xMax, pos.y), out _) < 1.02f)
                        continue;
                }

                _placedRects.Add(r);
                CreateLabel(objName, text, pos, worldHeight, 0f, color, withHalo: true);
                return;
            }
        }

        private bool OverlapsPlaced(Rect candidate)
        {
            for (int i = 0; i < _placedRects.Count; i++)
            {
                if (_placedRects[i].Overlaps(candidate))
                    return true;
            }
            return false;
        }

        private void CreateLabel(string objName, string text, Vector2 pos, float worldHeight,
            float angleDeg, Color color, bool withHalo)
        {
            const int fontSize = 64;
            float charSize = worldHeight / (fontSize * 0.1f);

            GameObject root = new GameObject($"MapLabel_{objName}");
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(pos.x, pos.y, 0.8f);
            root.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);

            if (withHalo)
            {
                // Subtle warm parchment shadow/halo keeps ink labels crisp over contour lines and hachures
                Vector2[] haloOffsets =
                {
                    new Vector2(0.045f, -0.045f),
                    new Vector2(-0.035f, 0.035f),
                    new Vector2(0.040f, 0.035f),
                    new Vector2(-0.035f, -0.040f)
                };
                for (int i = 0; i < haloOffsets.Length; i++)
                {
                    GameObject haloGo = new GameObject($"Halo_{i}");
                    haloGo.transform.SetParent(root.transform, false);
                    haloGo.transform.localPosition = new Vector3(haloOffsets[i].x, haloOffsets[i].y, 0.02f);
                    ConfigureTextMesh(haloGo, text, fontSize, charSize, ParchmentHalo, sortingOrder: -10);
                }
            }

            ConfigureTextMesh(root, text, fontSize, charSize, color, sortingOrder: -9);
            _labelObjects.Add(root);
        }

        private void ConfigureTextMesh(GameObject go, string text, int fontSize, float charSize, Color color, int sortingOrder)
        {
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = _font;
            tm.text = text;
            tm.fontSize = fontSize;
            tm.characterSize = charSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (_font != null && _font.material != null)
            {
                mr.sharedMaterial = _font.material;
            }
            mr.sortingOrder = sortingOrder;
        }

        private static string SpaceLetters(string s)
        {
            var sb = new StringBuilder(s.Length * 2);
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public void Clear()
        {
            for (int i = 0; i < _labelObjects.Count; i++)
            {
                if (_labelObjects[i] != null)
                {
                    if (Application.isPlaying)
                        Destroy(_labelObjects[i]);
                    else
                        DestroyImmediate(_labelObjects[i]);
                }
            }
            _labelObjects.Clear();
            _placedRects.Clear();
        }
    }
}
