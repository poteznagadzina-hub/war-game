using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Renders a faded last-known ghost marker with age timer for squads outside the
    /// Player Commander's direct Line of Sight.
    /// </summary>
    public class GhostMarkerView : MonoBehaviour
    {
        private Transform _counterPivot;
        private SpriteRenderer _bodyRenderer;
        private SpriteRenderer _selectionRenderer;
        private SpriteRenderer _iconRenderer;
        private SpriteRenderer _chevronRenderer;
        private TextMesh _ageLabel;

        private Color _baseColor;
        private UnitArchetype _tempArch;

        public void Initialize(int squadId, Faction faction, UnitType type)
        {
            _tempArch = UnitArchetype.CreateDefault(type);
            _baseColor = SquadView.GetFactionColor(faction, type);

            _counterPivot = new GameObject("CounterPivot").transform;
            _counterPivot.SetParent(transform, false);

            GameObject bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(_counterPivot, false);
            bodyGo.transform.localScale = new Vector3(_tempArch.depth, _tempArch.width * 0.5f, 1f);
            _bodyRenderer = bodyGo.AddComponent<SpriteRenderer>();
            _bodyRenderer.sprite = ProceduralArt.GetUnitCounterSprite();
            _bodyRenderer.color = new Color(_baseColor.r, _baseColor.g, _baseColor.b, 0.45f);
            _bodyRenderer.sortingOrder = 17;

            GameObject selGo = new GameObject("Selection");
            selGo.transform.SetParent(_counterPivot, false);
            selGo.transform.localScale = new Vector3(_tempArch.depth + 0.35f, (_tempArch.width + 0.35f) * 0.5f, 1f);
            _selectionRenderer = selGo.AddComponent<SpriteRenderer>();
            _selectionRenderer.sprite = ProceduralArt.GetSelectionFrameSprite();
            _selectionRenderer.color = new Color(1f, 0.85f, 0.25f, 0.8f);
            _selectionRenderer.sortingOrder = 18;

            GameObject iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(_counterPivot, false);
            float iconSize = Mathf.Min(_tempArch.depth, _tempArch.width) * 0.80f;
            iconGo.transform.localScale = new Vector3(iconSize, iconSize, 1f);
            _iconRenderer = iconGo.AddComponent<SpriteRenderer>();
            _iconRenderer.sprite = ProceduralArt.GetUnitIconSprite(type);
            _iconRenderer.color = new Color(0.95f, 0.90f, 0.78f, 0.55f);
            _iconRenderer.sortingOrder = 18;

            GameObject chevGo = new GameObject("Chevron");
            chevGo.transform.SetParent(_counterPivot, false);
            chevGo.transform.localPosition = new Vector3(_tempArch.depth * 0.5f + 0.22f, 0f, 0f);
            chevGo.transform.localScale = new Vector3(0.62f, 0.62f, 1f);
            _chevronRenderer = chevGo.AddComponent<SpriteRenderer>();
            _chevronRenderer.sprite = ProceduralArt.GetFacingChevronSprite();
            _chevronRenderer.color = new Color(0.92f, 0.86f, 0.68f, 0.45f);
            _chevronRenderer.sortingOrder = 18;

            GameObject lblGo = new GameObject("AgeLabel");
            lblGo.transform.SetParent(transform, false);
            float barY = Mathf.Max(_tempArch.width, _tempArch.depth) * 0.45f + 0.65f;
            lblGo.transform.localPosition = new Vector3(0f, barY, 0f);
            lblGo.transform.localScale = new Vector3(0.13f, 0.13f, 1f);
            _ageLabel = lblGo.AddComponent<TextMesh>();
            _ageLabel.font = ProceduralArt.GetGameFont();
            _ageLabel.fontSize = 34;
            _ageLabel.anchor = TextAnchor.MiddleCenter;
            _ageLabel.alignment = TextAlignment.Center;

            MeshRenderer mr = lblGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _ageLabel.font.material;
            mr.sortingOrder = 19;
        }

        public void Refresh(SquadReport report, bool show, bool isSelected, float currentBattleTime)
        {
            gameObject.SetActive(show && report != null);
            if (!show || report == null) return;

            transform.position = new Vector3(report.position.x, report.position.y, -0.08f);
            _counterPivot.rotation = Quaternion.Euler(0f, 0f, report.headingDeg);
            _iconRenderer.transform.rotation = Quaternion.identity;
            _selectionRenderer.enabled = isSelected;

            int ageSec = Mathf.Max(0, Mathf.RoundToInt(currentBattleTime - report.timestamp));
            if (!report.isAlive)
            {
                _ageLabel.text = "LOST";
                _ageLabel.color = new Color(0.95f, 0.40f, 0.35f, 0.90f);
                _bodyRenderer.color = new Color(0.32f, 0.28f, 0.24f, 0.35f);
            }
            else if (report.state == SquadState.Routing)
            {
                _ageLabel.text = $"ROUT ({ageSec}s)";
                _ageLabel.color = new Color(0.98f, 0.60f, 0.32f, 0.90f);
                _bodyRenderer.color = new Color(_baseColor.r, _baseColor.g, _baseColor.b, 0.42f);
            }
            else
            {
                _ageLabel.text = $"{ageSec}s ago";
                _ageLabel.color = new Color(0.92f, 0.87f, 0.72f, 0.85f);
                _bodyRenderer.color = new Color(_baseColor.r, _baseColor.g, _baseColor.b, 0.46f);
            }
        }
    }
}
