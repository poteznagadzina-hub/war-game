namespace WarGame.Campaign
{
    public partial class CampaignSimulation
    {
        // ----------------------------------------------------------------
        // Internal Event Wiring Between Systems
        // ----------------------------------------------------------------

        private void HandlePassedCouncilMotion(PoliticalMotion motion)
        {
            if (State == null || motion == null) return;

            switch (motion.motionType)
            {
                case MotionType.DeclareWar:
                    DiplomacyTradeSystem.DeclareWar(
                        State, World, motion.kingdomId, motion.targetKingdomId, null, out _, out _);
                    break;

                case MotionType.ProposePeace:
                    ExecutePassedPeaceMotion(motion);
                    break;

                case MotionType.TradePact:
                    DiplomacyTradeSystem.SignKingdomTradePact(
                        State, motion.kingdomId, motion.targetKingdomId, out _);
                    break;

                case MotionType.RecruitmentPact:
                    DiplomacyTradeSystem.SignRecruitmentDeal(
                        State, motion.kingdomId, motion.targetKingdomId, out _);
                    break;

                case MotionType.TariffChange:
                    DiplomacyTradeSystem.SetKingdomTariff(
                        State, motion.kingdomId, motion.targetKingdomId, motion.newTaxRate, false, out _);
                    break;

                case MotionType.Embargo:
                    DiplomacyTradeSystem.SetKingdomTariff(
                        State, motion.kingdomId, motion.targetKingdomId, 1.0f, true, out _);
                    break;
            }
        }

        private void ExecutePassedPeaceMotion(PoliticalMotion motion)
        {
            PeaceTreatyDraft draft = motion.peaceDraft;
            int targetKingdomId = motion.targetKingdomId > 0
                ? motion.targetKingdomId
                : (draft != null ? draft.targetKingdomId : -1);

            WarState war = DiplomacyTradeSystem.FindActiveWarBetween(State, motion.kingdomId, targetKingdomId);
            if (war == null) return;

            if (draft == null || draft.warId <= 0)
            {
                draft = new PeaceTreatyDraft
                {
                    warId = war.warId,
                    proposerKingdomId = motion.kingdomId,
                    targetKingdomId = targetKingdomId,
                    truceMonths = DiplomacyTradeSystem.DefaultTruceMonths
                };
            }
            else
            {
                draft.warId = war.warId;
                if (draft.proposerKingdomId <= 0) draft.proposerKingdomId = motion.kingdomId;
                if (draft.targetKingdomId <= 0) draft.targetKingdomId = targetKingdomId;
            }

            if (DiplomacyTradeSystem.EvaluatePeaceAcceptance(State, World, draft, out _, out _))
            {
                DiplomacyTradeSystem.ExecutePeaceTreaty(State, World, draft, HandleFiefAnnexed, out _, out _);
            }
            else
            {
                KingdomState tk = State.GetKingdom(targetKingdomId);
                State.AddLog("Diplomacy", $"{tk?.name ?? "The enemy"} rejected the council's peace terms.");
            }
        }

        private void HandleFiefAnnexed(int fiefId, int victorKingdomId, int occupierLordId)
        {
            if (State == null) return;

            PoliticalMotion grantMotion = PoliticsSystem.QueueAnnexedFiefDistribution(
                State,
                World,
                fiefId,
                victorKingdomId,
                occupierLordId);

            LordState player = State.GetPlayerLord();
            if (player != null && player.kingdomId == victorKingdomId)
            {
                CongiaFiefDef fDef = World.GetFief(fiefId);
                string fName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
                string msg = grantMotion != null
                    ? $"Annexed {fName}: {grantMotion.summary}"
                    : $"Annexed {fName} claimed under Right of Conquest!";
                OnUrgentNotification?.Invoke(msg, fiefId);
            }
        }

        private void HandleEncounterTriggered(PendingEncounter encounter)
        {
            if (State == null || encounter == null) return;

            State.hasActiveEncounter = true;
            State.activeEncounter = encounter;

            if (AutoPauseOnEncounter)
            {
                SpeedLevel = 0;
                _dayAccumulator = 0f;
            }

            OnEncounterTriggered?.Invoke(encounter);
        }

        private void HandleFiefOccupied(int fiefId, int occupierKingdomId, int occupierLordId)
        {
            if (State == null) return;

            if (State.wars != null)
            {
                for (int i = 0; i < State.wars.Count; i++)
                {
                    WarState w = State.wars[i];
                    if (w != null && w.isActive && w.InvolvesKingdom(occupierKingdomId))
                        DiplomacyTradeSystem.RecalculateWarscore(State, World, w);
                }
            }

            LordState player = State.GetPlayerLord();
            FiefState fief = State.GetFief(fiefId);
            if (player != null && fief != null &&
                (fief.ownerLordId == player.id || occupierLordId == player.id))
            {
                CongiaFiefDef fDef = World.GetFief(fiefId);
                string fName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
                string msg = occupierLordId == player.id
                    ? $"Your warhost occupied {fName}!"
                    : $"Enemy forces occupied your fief of {fName}!";
                OnUrgentNotification?.Invoke(msg, fiefId);
            }

            OnStateChanged?.Invoke();
        }

        private int CountActivePlayerMotions(int playerKingdomId)
        {
            if (State == null || State.motions == null || playerKingdomId <= 0) return 0;
            int count = 0;
            for (int i = 0; i < State.motions.Count; i++)
            {
                PoliticalMotion m = State.motions[i];
                if (m != null && !m.resolved && m.kingdomId == playerKingdomId)
                    count++;
            }
            return count;
        }

        private PoliticalMotion FindLatestActivePlayerMotion(int playerKingdomId)
        {
            if (State == null || State.motions == null || playerKingdomId <= 0) return null;
            for (int i = State.motions.Count - 1; i >= 0; i--)
            {
                PoliticalMotion m = State.motions[i];
                if (m != null && !m.resolved && m.kingdomId == playerKingdomId)
                    return m;
            }
            return null;
        }

        private int CountActivePlayerChallenges(int playerLordId)
        {
            if (State == null || State.clanChallenges == null || playerLordId <= 0) return 0;
            int count = 0;
            for (int i = 0; i < State.clanChallenges.Count; i++)
            {
                ClanChallengeEvent c = State.clanChallenges[i];
                if (c != null && !c.resolved && (c.targetLordId == playerLordId || c.challengerLordId == playerLordId))
                    count++;
            }
            return count;
        }

        private ClanChallengeEvent FindLatestActivePlayerChallenge(int playerLordId)
        {
            if (State == null || State.clanChallenges == null || playerLordId <= 0) return null;
            for (int i = State.clanChallenges.Count - 1; i >= 0; i--)
            {
                ClanChallengeEvent c = State.clanChallenges[i];
                if (c != null && !c.resolved && (c.targetLordId == playerLordId || c.challengerLordId == playerLordId))
                    return c;
            }
            return null;
        }
    }
}
