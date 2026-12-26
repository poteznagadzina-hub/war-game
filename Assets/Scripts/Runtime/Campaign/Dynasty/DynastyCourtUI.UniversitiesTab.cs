using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class DynastyCourtUI
    {
        private static readonly string[] UniSubTabTitles =
        {
            "Stakes & Ownership",
            "Research Grants",
            "Faculty & Dean",
            "Elite Graduates",
            "Great Works"
        };

        private void BuildUniversitiesPatronageView(CampaignState state, RectTransform content)
        {
            UniversityPatronageEngine.EnsureInitialized(state);
            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;
            LordState player = state.GetPlayerLord();
            if (player == null || state.dynasty.universities == null || state.dynasty.universities.Count == 0)
            {
                AddSimpleLine(content, "No universities available.", 26f);
                return;
            }

            UniversityState sel = state.dynasty.GetUniversity(_selectedUniversityId);
            if (sel == null)
            {
                sel = state.dynasty.universities[0];
                _selectedUniversityId = sel.universityId;
            }

            // University selector strip
            AddSectionHeader(content, $"Select University ({state.dynasty.universities.Count} Seats of Learning)");
            for (int i = 0; i < state.dynasty.universities.Count; i++)
            {
                UniversityState u = state.dynasty.universities[i];
                int uid = u.universityId;
                int stake = UniversityPatronageEngine.GetStakePercent(u, player.id);
                bool ctrl = UniversityPatronageEngine.HasControllingStake(u, player.id);
                float q = UniversityPatronageEngine.ComputeQualityScore(state, u);
                float ceil = UniversityPatronageEngine.ComputeQualityCeiling(state, u);
                int evCount = u.CountUnresolvedEvents();
                string tag = u.kind == UniversityKind.PlayerFounded ? "<color=#8CD97A>[FOUNDED]</color>"
                    : (ctrl ? $"<color=#E8C257>[{stake}% CTRL]</color>" : (stake > 0 ? $"<color=#72B8F0>[{stake}%]</color>" : ""));
                string evTag = evCount > 0 ? $"  <color=#F05A4A>[{evCount}!]</color>" : "";

                RectTransform row = CreateBox(content, $"UniSel_{uid}", 36f,
                    uid == sel.universityId ? new Color(0.20f, 0.14f, 0.10f, 0.96f) : new Color(0.11f, 0.09f, 0.10f, 0.90f));
                BloodlinesUIHelper.CreateText(row, "Txt",
                    $"<b>{u.name}</b>  T{u.prestigeTier}  •  Q {q:0.#}/{ceil:0}  {tag}{evTag}",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.80f, 1f), new Vector2(10f, 0f), new Vector2(-4f, 0f), _bodyFont, FontStyle.Normal);
                BloodlinesUIHelper.CreateButton(row, "Open", uid == sel.universityId ? "Selected" : "Manage", 10, _bodyFont, b1, _white, uid == sel.universityId,
                    new Vector2(0.82f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero,
                    () => { _selectedUniversityId = uid; RefreshNow(); });
            }

            // Selected University Summary & Pending Events Banner
            float quality = UniversityPatronageEngine.ComputeQualityScore(state, sel);
            float ceiling = UniversityPatronageEngine.ComputeQualityCeiling(state, sel);
            float libBonus = UniversityPatronageEngine.GetManorLibrarySynergyQuality(state, sel);
            int libLv = HouseCouncilAndManorEngine.GetActiveLibraryLevel(state, player.id);
            int playerStake = UniversityPatronageEngine.GetStakePercent(sel, player.id);
            bool hasControl = UniversityPatronageEngine.HasControllingStake(sel, player.id);

            RectTransform summary = CreateBox(content, "UniSummary", 60f, new Color(0.14f, 0.11f, 0.09f, 0.95f));
            BloodlinesUIHelper.CreateText(summary, "Info",
                $"<b>{sel.name}</b>  <color=#E8C257>Prestige Tier {sel.prestigeTier}/5</color>  •  XP {sel.prestigeXp:0}\n" +
                $"<size=10>Quality <b>{quality:0.#}</b> / {ceiling:0}  •  Endowment Lv {sel.endowmentLevel} ({sel.endowmentFund:0}u)  •  Manor Lib Lv {libLv} (+{libBonus:0.#}Q)  •  Your Stake: <b>{playerStake}%</b>{(hasControl ? " (Controlling)" : "")}</size>",
                11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f), _bodyFont, FontStyle.Normal);

            BuildPendingUniversityEventsSection(state, player, sel, content);

            // Sub-tab bar
            RectTransform subBar = CreateBox(content, "UniSubBar", 34f, new Color(0.10f, 0.09f, 0.10f, 0.92f));
            for (int i = 0; i < UniSubTabTitles.Length; i++)
            {
                int stIdx = i;
                float x0 = i * (1f / UniSubTabTitles.Length);
                BloodlinesUIHelper.CreateButton(subBar, $"Sub_{i}", UniSubTabTitles[i], 10, _bodyFont, b1, _white, _universitySubTab == stIdx,
                    new Vector2(x0 + 0.005f, 0.10f), new Vector2(x0 + (1f / UniSubTabTitles.Length) - 0.005f, 0.90f),
                    Vector2.zero, Vector2.zero,
                    () => { _universitySubTab = stIdx; RefreshNow(); });
            }

            switch (_universitySubTab)
            {
                case 0: BuildUniStakesSubTab(state, player, sel, b1, b3, content); break;
                case 1: BuildUniGrantsSubTab(state, player, sel, b1, b3, content); break;
                case 2: BuildUniFacultySubTab(state, player, sel, b1, b3, content); break;
                case 3: BuildUniGraduatesSubTab(state, player, sel, b1, b3, content); break;
                case 4: BuildUniGreatWorksSubTab(state, sel, content); break;
            }
        }

        private void BuildUniStakesSubTab(CampaignState state, LordState player, UniversityState uni, BloodlinesButtonSprites b1, BloodlinesButtonSprites b3, RectTransform content)
        {
            int curStake = UniversityPatronageEngine.GetStakePercent(uni, player.id);
            float disc = UniversityPatronageEngine.GetTuitionDiscountPct(state, player.id, uni.capitalKingdomId);
            float cost10 = UniversityPatronageEngine.GetStakeShareCost(uni, player.id, 10);
            int to51 = Math.Max(0, UniversityPatronageCatalog.ControllingStakeThreshold - curStake);
            float cost51 = to51 > 0 ? UniversityPatronageEngine.GetStakeShareCost(uni, player.id, to51) : 0f;

            RectTransform fin = CreateBox(content, "UniFin", 76f, new Color(0.11f, 0.10f, 0.12f, 0.94f));
            BloodlinesUIHelper.CreateText(fin, "Txt",
                $"<b>Patronage &amp; Finances</b>  (Treasury: <color=#E8C257>{player.gold:0}u</color>)\n" +
                $"<size=10>Last Month — Revenue: {uni.lastMonthRevenue:0}u  •  Upkeep: {uni.lastMonthUpkeep:0}u  •  Dividends Paid: {uni.lastMonthDividends:0}u  •  Net Profit: {uni.lastMonthNetProfit:0}u\n" +
                $"Tuition Discount: {disc * 100f:0}%  •  Foreign Heirs Enrolled: {uni.foreignHeirs.Count}/{UniversityPatronageCatalog.MaxForeignHeirs}  •  Base Upkeep: {uni.dailyProfessorUpkeep:0}u/day</size>",
                11, TextAnchor.UpperLeft, BloodlinesUIHelper.MainWhite,
                new Vector2(0f, 0.42f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -6f), _bodyFont, FontStyle.Normal);

            if (uni.kind == UniversityKind.Capital && curStake < 100)
            {
                BloodlinesUIHelper.CreateButton(fin, "Buy10", $"Buy +10% ({cost10:0}u)", 10, _bodyFont, b1, _white, player.gold >= cost10,
                    new Vector2(0.02f, 0.08f), new Vector2(0.32f, 0.38f), Vector2.zero, Vector2.zero,
                    () => { UniversityPatronageEngine.BuyUniversityStake(state, player.id, uni.universityId, 10, out string msg); SetFeedback(msg); });
                if (to51 > 0)
                {
                    BloodlinesUIHelper.CreateButton(fin, "Buy51", $"Takeover +{to51}% → 51% ({cost51:0}u)", 10, _bodyFont, b3, _white, player.gold >= cost51,
                        new Vector2(0.34f, 0.08f), new Vector2(0.70f, 0.38f), Vector2.zero, Vector2.zero,
                        () => { UniversityPatronageEngine.BuyUniversityStake(state, player.id, uni.universityId, to51, out string msg); SetFeedback(msg); });
                }
            }

            float endowAmt = 1500f;
            BloodlinesUIHelper.CreateButton(fin, "Endow", $"Endow +{endowAmt:0}u", 10, _bodyFont, b3, _white, player.gold >= endowAmt,
                new Vector2(0.72f, 0.08f), new Vector2(0.98f, 0.38f), Vector2.zero, Vector2.zero,
                () => { UniversityPatronageEngine.InvestEndowment(state, player.id, uni.universityId, endowAmt, out string msg); SetFeedback(msg); });

            // House research bonuses summary
            UniversityBonusSummary sum = UniversityPatronageEngine.GetHouseBonuses(state, player.id);
            RectTransform bBox = CreateBox(content, "HouseResearchSum", 52f, new Color(0.10f, 0.13f, 0.10f, 0.92f));
            BloodlinesUIHelper.CreateText(bBox, "Txt",
                $"<b>House Research Unlocks ({sum.completedCount} Grants, {sum.breakthroughCount} Breakthroughs)</b>\n" +
                $"<size=10>Mil: +{(sum.martialPowerBonusPct * 100f):0}% Power, +{(sum.weaponDamageBonusPct * 100f):0}% Wpn, Siege x{sum.siegeProgressMult:0.00}  •  " +
                $"Eco: Yield x{sum.productionYieldMult:0.00}, APR -{sum.bankingAprReduction * 100f:0}%  •  " +
                $"Med: Mort x{sum.elderMortalityMult:0.00}  •  Law: Vote x{sum.councilVoteWeightMult:0.00}</size>",
                10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f), _bodyFont, FontStyle.Normal);
        }

        private void BuildUniGrantsSubTab(CampaignState state, LordState player, UniversityState uni, BloodlinesButtonSprites b1, BloodlinesButtonSprites b3, RectTransform content)
        {
            bool hasCtrl = UniversityPatronageEngine.HasControllingStake(uni, player.id);
            int myStake = UniversityPatronageEngine.GetStakePercent(uni, player.id);

            if (uni.activeGrants != null && uni.activeGrants.Count > 0)
            {
                AddSectionHeader(content, $"Active Research Grants ({uni.activeGrants.Count}/{UniversityPatronageCatalog.MaxConcurrentGrants})");
                for (int i = 0; i < uni.activeGrants.Count; i++)
                {
                    ActiveResearchGrant g = uni.activeGrants[i];
                    RectTransform card = CreateBox(content, $"ActGrant_{g.grantId}", 56f, new Color(0.12f, 0.14f, 0.11f, 0.94f));
                    string bt = g.isBreakthrough ? " <color=#D8A2FF>[BREAKTHROUGH]</color>" : "";
                    BloodlinesUIHelper.CreateText(card, "Txt",
                        $"<b>{g.title}</b>{bt}  (T{g.tier} {UniversityPatronageCatalog.GetFacultyLabel(g.faculty)})\n" +
                        $"<size=10>Progress: <b>{g.daysCompleted:0}/{g.durationDays}d</b>  •  Fail Risk: {g.failureChance * 100f:0}%  •  {g.effectSummary}</size>",
                        11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                        Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f), _bodyFont, FontStyle.Normal);
                }
            }

            AddSectionHeader(content, "Annual Research Proposals");
            if (uni.proposals == null || uni.proposals.Count == 0)
            {
                AddSimpleLine(content, "No open proposals remaining this year.", 24f);
                return;
            }
            for (int i = 0; i < uni.proposals.Count; i++)
            {
                ResearchProposal p = uni.proposals[i];
                int pid = p.proposalId;
                string bt = p.isBreakthrough ? " <color=#D8A2FF>[BREAKTHROUGH]</color>" : "";
                RectTransform card = CreateBox(content, $"Prop_{pid}", 66f, new Color(0.12f, 0.10f, 0.13f, 0.94f));
                BloodlinesUIHelper.CreateText(card, "Txt",
                    $"<b>{p.title}</b>{bt}  <color=#E8C257>T{p.tier} • {p.riskLevel}</color>\n" +
                    $"<size=10>{UniversityPatronageCatalog.GetFacultyLabel(p.faculty)}  •  {p.fundingCost:0}u • {p.durationDays}d  •  Votes +{p.votesYes:0}/-{p.votesNo:0}\n{p.effectSummary}</size>",
                    10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.72f, 1f), new Vector2(10f, 2f), new Vector2(-4f, -2f), _bodyFont, FontStyle.Normal);

                if (hasCtrl)
                {
                    ResearchProposal capturedProp = p;
                    StyledButton fundBtn = BloodlinesUIHelper.CreateButton(card, "Fund", $"Fund {p.fundingCost:0}u", 10, _bodyFont, b3, _white, player.gold >= p.fundingCost,
                        new Vector2(0.74f, 0.20f), new Vector2(0.98f, 0.80f), Vector2.zero, Vector2.zero,
                        () => { UniversityPatronageEngine.FundResearchGrant(state, player.id, uni.universityId, pid, out _, out string msg); SetFeedback(msg); });
                    TooltipTrigger.AttachDynamic(fundBtn.button.gameObject, () => MathBreakdownBuilder.BuildFundGrantPreview(capturedProp));
                }
                else if (myStake > 0)
                {
                    BloodlinesUIHelper.CreateButton(card, "VoteY", "Vote Yes", 10, _bodyFont, b1, _white, true,
                        new Vector2(0.74f, 0.20f), new Vector2(0.98f, 0.80f), Vector2.zero, Vector2.zero,
                        () => { UniversityPatronageEngine.VoteOnProposal(state, player.id, uni.universityId, pid, true, out string msg); SetFeedback(msg); });
                }
            }
        }

        private void BuildUniFacultySubTab(CampaignState state, LordState player, UniversityState uni, BloodlinesButtonSprites b1, BloodlinesButtonSprites b3, RectTransform content)
        {
            bool hasCtrl = UniversityPatronageEngine.HasControllingStake(uni, player.id);
            DynastyCharacter selChar = state.dynasty.GetCharacter(_selectedCharId);
            string selLabel = selChar != null ? selChar.firstName : "None";

            AddSectionHeader(content, $"Dean &amp; Faculty Chairs  (Selected noble: {selLabel})");
            for (int i = 0; i < uni.faculty.Count; i++)
            {
                FacultyAppointment ap = uni.faculty[i];
                FacultyRole role = ap.role;
                string famTag = ap.isDynastyMember ? " <color=#8CD97A>[Dynasty]</color>" : " <color=#A8A8A8>[Hired]</color>";
                RectTransform card = CreateBox(content, $"Fac_{role}", 52f, new Color(0.11f, 0.10f, 0.11f, 0.94f));
                BloodlinesUIHelper.CreateText(card, "Txt",
                    $"<b>{UniversityPatronageCatalog.GetRoleLabel(role)}:</b> {ap.externalName}{famTag}\n" +
                    $"<size=10>Skill: {ap.skillRating:0.#}  •  Wage: {ap.dailyWage:0}/day  •  Renown Gen.: {ap.renownGenerated:0.#}</size>",
                    11, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.66f, 1f), new Vector2(10f, 2f), new Vector2(-4f, -2f), _bodyFont, FontStyle.Normal);

                if (hasCtrl)
                {
                    BloodlinesUIHelper.CreateButton(card, "Assign", "Appoint\nSelected", 9, _bodyFont, b3, _white, selChar != null,
                        new Vector2(0.68f, 0.14f), new Vector2(0.84f, 0.86f), Vector2.zero, Vector2.zero,
                        () => { UniversityPatronageEngine.AppointDynastyFaculty(state, player.id, uni.universityId, _selectedCharId, role, out string msg); SetFeedback(msg); });
                    BloodlinesUIHelper.CreateButton(card, "Vac", "Vacate", 9, _bodyFont, b1, _white, true,
                        new Vector2(0.85f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero,
                        () => { UniversityPatronageEngine.VacateFacultyRole(state, player.id, uni.universityId, role, out string msg); SetFeedback(msg); });
                }
            }
        }

        private void BuildUniGraduatesSubTab(CampaignState state, LordState player, UniversityState uni, BloodlinesButtonSprites b1, BloodlinesButtonSprites b3, RectTransform content)
        {
            AddSectionHeader(content, $"Elite Graduates Pipeline ({uni.graduatePool.Count}/{UniversityPatronageCatalog.MaxGraduatePoolSize})");
            if (uni.graduatePool == null || uni.graduatePool.Count == 0)
            {
                AddSimpleLine(content, "No elite graduates ready yet. Higher Quality spawns stronger candidates every 180 days.", 28f);
                return;
            }
            int childId = _selectedCharId;
            for (int i = 0; i < uni.graduatePool.Count; i++)
            {
                UniversityGraduateCandidate g = uni.graduatePool[i];
                int cid = g.candidateId;
                RectTransform card = CreateBox(content, $"Grad_{cid}", 62f, new Color(0.11f, 0.12f, 0.11f, 0.94f));
                BloodlinesUIHelper.CreateText(card, "Txt",
                    $"<b>{g.firstName}</b> <color=#E8C257>({UniversityCatalog.GetDegreeLabel(g.degree)} • {UniversityPatronageCatalog.GetFacultyLabel(g.faculty)})</color>\n" +
                    $"<size=10>M:{g.martial} S:{g.stewardship} D:{g.diplomacy} I:{g.intrigue} V:{g.valor} • Edu:{g.education:0}  •  Stipend {g.monthlyStipend:0}u/mo</size>",
                    10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    new Vector2(0f, 0f), new Vector2(0.64f, 1f), new Vector2(10f, 2f), new Vector2(-4f, -2f), _bodyFont, FontStyle.Normal);

                BloodlinesUIHelper.CreateButton(card, "Council", $"Council\n({g.recruitCost:0}u)", 9, _bodyFont, b3, _white, player.gold >= g.recruitCost,
                    new Vector2(0.66f, 0.14f), new Vector2(0.82f, 0.86f), Vector2.zero, Vector2.zero,
                    () => { UniversityPatronageEngine.RecruitGraduateToCouncil(state, player.id, uni.universityId, cid, out _, out string msg); SetFeedback(msg); });
                float tutorFee = (float)Math.Round(g.recruitCost * 0.6f);
                BloodlinesUIHelper.CreateButton(card, "Tutor", $"Tutor Sel.\n({tutorFee:0}u)", 9, _bodyFont, b1, _white, player.gold >= tutorFee,
                    new Vector2(0.83f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero,
                    () => { UniversityPatronageEngine.HireGraduateAsTutor(state, player.id, uni.universityId, cid, childId, out string msg); SetFeedback(msg); });
            }
        }

        private void BuildUniGreatWorksSubTab(CampaignState state, UniversityState uni, RectTransform content)
        {
            AddSectionHeader(content, $"Great Works Archive ({uni.greatWorks.Count} Works • +{uni.greatWorksCeilingBonus:0.#} Ceiling Bonus)");
            if (uni.greatWorks == null || uni.greatWorks.Count == 0)
            {
                AddSimpleLine(content, "No Great Works archived yet. Complete Tier 3-5 grants or Dean Masterpieces to raise the quality ceiling.", 28f);
                return;
            }
            for (int i = uni.greatWorks.Count - 1; i >= 0; i--)
            {
                ArchivedGreatWorkRecord gw = uni.greatWorks[i];
                RectTransform card = CreateBox(content, $"GW_{gw.workId}", 50f, new Color(0.14f, 0.11f, 0.08f, 0.94f));
                BloodlinesUIHelper.CreateText(card, "Txt",
                    $"<b>\"{gw.title}\"</b>  <color=#E8C257>T{gw.tier} • +{gw.renownAwarded:0} Renown • +{gw.qualityCeilingBonus:0.#} Ceiling</color>\n" +
                    $"<size=10>{gw.authorName} ({UniversityPatronageCatalog.GetFacultyLabel(gw.faculty)})  •  {gw.originSummary}  •  {gw.dateString}</size>",
                    10, TextAnchor.MiddleLeft, BloodlinesUIHelper.MainWhite,
                    Vector2.zero, Vector2.one, new Vector2(10f, 3f), new Vector2(-10f, -3f), _bodyFont, FontStyle.Normal);
            }
        }
    }
}
