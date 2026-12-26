using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private void BuildEducationTab(CampaignState state, RectTransform root)
        {
            BloodlinesUIHelper.CreateScrollView(root, "EducationScroll", 8f,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, out RectTransform content);

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            LordState player = state.GetPlayerLord();
            DynastyCharacter pHead = player != null ? state.dynasty.GetHouseHead(player.id) : null;

            bool uniUnlocked = IsProgressiveTabUnlocked(ProgressiveTabId.Universities);
            bool uniNew = IsProgressiveTabNewlyUnlocked(ProgressiveTabId.Universities);
            if (!uniUnlocked && _educationSubMode == 1)
                _educationSubMode = 0;

            RectTransform modeRow = CreateBox(content, "EduModeRow", 34f, new Color(0.10f, 0.08f, 0.09f, 0.94f));
            BloodlinesUIHelper.CreateButton(modeRow, "ModeTrain", "Training & Enrollment", 11, _bodyFont, b1, _white, _educationSubMode == 0,
                new Vector2(0.01f, 0.12f), new Vector2(0.49f, 0.88f), Vector2.zero, Vector2.zero,
                () => { _educationSubMode = 0; RefreshNow(); });
            string uniLbl = uniNew ? "Universities & Patronage •" : "Universities & Patronage";
            StyledButton uniBtn = BloodlinesUIHelper.CreateButton(modeRow, "ModeUni", uniLbl, 11, _bodyFont, b3, _white, uniUnlocked && _educationSubMode == 1,
                new Vector2(0.51f, 0.12f), new Vector2(0.99f, 0.88f), Vector2.zero, Vector2.zero,
                () =>
                {
                    if (!IsProgressiveTabUnlocked(ProgressiveTabId.Universities))
                    {
                        SetFeedback(CampaignAlertEvaluator.TooltipUniversities);
                        return;
                    }
                    CampaignAlertEvaluator.MarkTabSeenUnlocked(state, ProgressiveTabId.Universities);
                    _educationSubMode = 1;
                    RefreshNow();
                });
            if (!uniUnlocked)
            {
                if (uniBtn.image != null) uniBtn.image.color = new Color(0.55f, 0.55f, 0.55f, 0.48f);
                if (uniBtn.label != null) uniBtn.label.color = new Color(0.55f, 0.55f, 0.55f, 0.72f);
                if (uniBtn.button != null) UIHoverTooltipTrigger.Attach(uniBtn.button.gameObject, CampaignAlertEvaluator.TooltipUniversities);
            }

            if (_educationSubMode == 1)
            {
                CampaignAlertEvaluator.MarkTabSeenUnlocked(state, ProgressiveTabId.Universities);
                BuildUniversitiesPatronageView(state, content);
                return;
            }

            AddSectionHeader(content, "Training Track (Applies to Tutor / Self-Train buttons)");
            RectTransform trackRow = CreateBox(content, "TrackRow", 36f, new Color(0.11f, 0.09f, 0.09f, 0.92f));
            TrainingTrack[] tracks = { TrainingTrack.Martial, TrainingTrack.Stewardship, TrainingTrack.Diplomacy, TrainingTrack.Intrigue, TrainingTrack.Valor, TrainingTrack.Scholarship };
            for (int i = 0; i < tracks.Length; i++)
            {
                TrainingTrack tr = tracks[i];
                float x0 = i * (1f / tracks.Length);
                BloodlinesUIHelper.CreateButton(trackRow, $"Tr_{tr}", tr.ToString(), 10, _bodyFont, b1, _white, _selectedTrainingTrack == tr,
                    new Vector2(x0 + 0.005f, 0.12f), new Vector2(x0 + (1f / tracks.Length) - 0.005f, 0.88f),
                    Vector2.zero, Vector2.zero,
                    () => { _selectedTrainingTrack = tr; RefreshNow(); });
            }

            AddSectionHeader(content, "House Children — Stackable Self-Training, Tutors & University");
            var children = new List<DynastyCharacter>();
            if (pHead != null && state.dynasty.characters != null)
            {
                for (int i = 0; i < state.dynasty.characters.Count; i++)
                {
                    DynastyCharacter ch = state.dynasty.characters[i];
                    if (ch == null || !ch.isAlive || ch.charId == pHead.charId) continue;
                    bool isChild = (pHead.childCharIds != null && pHead.childCharIds.Contains(ch.charId))
                                   || ch.originHouseLordId == state.playerLordId;
                    if (isChild) children.Add(ch);
                }
            }

            if (children.Count == 0)
            {
                AddSimpleLine(content, "No living children or young house members yet.", 26f);
            }
            else
            {
                for (int i = 0; i < children.Count; i++)
                {
                    DynastyCharacter ch = children[i];
                    int cid = ch.charId;
                    UniversityEnrollment enr = UniversityAndTrainingEngine.GetActiveEnrollment(state, cid);
                    string uniStr = enr != null
                        ? $"Enrolled: {UniversityCatalog.GetByKingdomId(enr.universityKingdomId)?.capitalName} ({enr.daysCompleted}/{enr.durationDays}d)"
                        : $"Degree: {UniversityCatalog.GetDegreeLabel(ch.degree)}";

                    RectTransform card = CreateBox(content, $"Child_{cid}", 86f, new Color(0.12f, 0.10f, 0.10f, 0.94f));
                    string heirTag = ch.isHeir ? " <color=#E8C257>[HEIR]</color>" : (ch.isBastard ? " <color=#EB75A3>[Bastard]</color>" : "");
                    BloodlinesUIHelper.CreateText(card, "Info",
                        $"<b>{ch.firstName}</b> ({ch.age}y){heirTag}  •  Edu {ch.education:0}  •  Beauty {ch.beauty:0}  •  Ren {ch.renown:0.#}\n" +
                        $"<size=10>M:{ch.martial} S:{ch.stewardship} D:{ch.diplomacy} I:{ch.intrigue} V:{ch.valor}  |  Track: {ch.activeTrainingTrack}  |  Self: {(ch.isSelfTrained ? "ON" : "OFF")}  |  Tutor: {ch.tutorTier}  |  {uniStr}</size>",
                        11, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                        new Vector2(0f, 0.44f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -6f), _bodyFont, FontStyle.Normal);

                    BloodlinesUIHelper.CreateButton(card, "Sel", "Inspect", 10, _bodyFont, b1, _white, _selectedCharId == cid,
                        new Vector2(0.01f, 0.08f), new Vector2(0.13f, 0.40f), Vector2.zero, Vector2.zero,
                        () => { _selectedCharId = cid; RefreshNow(); });

                    BloodlinesUIHelper.CreateButton(card, "Self", ch.isSelfTrained ? "Self: ON" : "Self-Train", 10, _bodyFont, b1, _white, ch.isSelfTrained,
                        new Vector2(0.14f, 0.08f), new Vector2(0.32f, 0.40f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            UniversityAndTrainingEngine.ToggleSelfTraining(state, state.playerLordId, cid, !ch.isSelfTrained, _selectedTrainingTrack, out string msg);
                            SetFeedback(msg);
                        });

                    TutorTier nextTier = (TutorTier)(((int)ch.tutorTier + 1) % 4);
                    BloodlinesUIHelper.CreateButton(card, "Tutor", $"Tutor → {nextTier}", 10, _bodyFont, b1, _white, ch.tutorTier != TutorTier.None,
                        new Vector2(0.33f, 0.08f), new Vector2(0.57f, 0.40f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            UniversityAndTrainingEngine.SetTutor(state, state.playerLordId, cid, nextTier, _selectedTrainingTrack, out string msg);
                            SetFeedback(msg);
                        });

                    BloodlinesUIHelper.CreateButton(card, "Heir", ch.isHeir ? "Is Heir" : "Set Heir", 10, _bodyFont, b3, _white, ch.isHeir,
                        new Vector2(0.58f, 0.08f), new Vector2(0.74f, 0.40f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            LifecycleAndSuccessionEngine.DesignateHeir(state, state.playerLordId, cid, out string msg);
                            SetFeedback(msg);
                        });

                    BloodlinesUIHelper.CreateButton(card, "Match", "Match", 10, _bodyFont, b1, _white, false,
                        new Vector2(0.75f, 0.08f), new Vector2(0.99f, 0.40f), Vector2.zero, Vector2.zero,
                        () =>
                        {
                            _proposalCharAId = cid;
                            _activeTab = DynastyTab.MarriagesAndBall;
                            RefreshNow();
                        });
                }
            }

            // 6 Capital Universities Catalog
            AddSectionHeader(content, "Congia Capital Universities (Enroll selected noble, age 12+)");
            IReadOnlyList<CapitalUniversityDef> unis = UniversityCatalog.GetAll();
            int studentId = _selectedCharId;
            for (int i = 0; i < unis.Count; i++)
            {
                CapitalUniversityDef uni = unis[i];
                bool accessible = UniversityAndTrainingEngine.CanAccessUniversityForLord(state, state.playerLordId, uni.kingdomId, out float tuition, out string accMsg);
                RectTransform uRow = CreateBox(content, $"Uni_{uni.kingdomId}", 64f, new Color(0.11f, 0.11f, 0.13f, 0.94f));
                BloodlinesUIHelper.CreateText(uRow, "Txt",
                    $"<b>{uni.universityName}</b>  <color=#E8C257>({uni.specialtyTitle})</color>\n" +
                    $"<size=10>{uni.description}  |  <color={(accessible ? "#8CD97A" : "#F05A4A")}>{accMsg}</color></size>",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.78f, 1f), new Vector2(10f, 2f), new Vector2(-4f, -2f), _bodyFont, FontStyle.Normal);

                int ukId = uni.kingdomId;
                BloodlinesUIHelper.CreateButton(uRow, "Enroll", accessible ? $"Enroll {tuition:0}u" : "Closed", 11, _bodyFont, accessible ? b3 : b1, _white, accessible,
                    new Vector2(0.79f, 0.20f), new Vector2(0.98f, 0.80f), Vector2.zero, Vector2.zero,
                    () =>
                    {
                        UniversityAndTrainingEngine.EnrollInUniversity(state, state.playerLordId, studentId, ukId, out _, out string msg);
                        SetFeedback(msg);
                    });
            }
        }
    }
}
