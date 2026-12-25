using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# Best-of-3 Pass-of-Arms mini-game state machine.
    /// Supports Charge > Feint > Brace > Charge, Measured/Commit/Flourish effort,
    /// stat-scaled timing sweet spots, Telegraph/Tell accuracy, Imperial Pass 3 Oratory/Tactics,
    /// Nomadic fast bar &amp; mounted-archery bonuses, Feudal Charge/Brace bonuses, and Merchant Crowd Favor.
    /// </summary>
    public static class TournamentBoutEngine
    {
        public const float NomadicNeedleSpeed = 1.45f;
        public const float DefaultNeedleSpeed = 1.00f;
        public const int MaxMomentum = 3;

        public static PassOfArmsSession CreateSession(
            TournamentState tournament,
            TournamentBout bout,
            TournamentCompetitor playerComp,
            TournamentCompetitor aiComp,
            Random rng)
        {
            if (tournament == null || bout == null || playerComp == null || aiComp == null)
                return null;

            if (rng == null) rng = new Random(tournament.tournamentId * 733 + bout.boutId * 31 + 17);

            float pMaxPoise = 100f + playerComp.martial * 1.5f + playerComp.valor * 1.0f;
            float aMaxPoise = 100f + aiComp.martial * 1.5f + aiComp.valor * 1.0f;

            var session = new PassOfArmsSession
            {
                tournamentId = tournament.tournamentId,
                boutId = bout.boutId,
                flavor = tournament.flavor,
                playerCharId = playerComp.charId,
                aiCharId = aiComp.charId,
                playerName = playerComp.displayName,
                aiName = aiComp.displayName,
                passNumber = 1,
                currentPassKind = ResolvePassKind(tournament.flavor, 1),
                playerPoise = pMaxPoise,
                playerMaxPoise = pMaxPoise,
                aiPoise = aMaxPoise,
                aiMaxPoise = aMaxPoise,
                playerMomentum = 1,
                aiMomentum = 1,
                playerCrowdFavor = 20f,
                aiCrowdFavor = 20f,
                sweetSpotCenter = 0.50f,
                needleSpeed = tournament.flavor == TournamentFlavor.NomadicSteppeGames ? NomadicNeedleSpeed : DefaultNeedleSpeed,
                isComplete = false
            };

            session.sweetSpotHalfWidth = ComputeSweetSpotHalfWidth(playerComp, tournament.flavor, session.currentPassKind);
            PrepareTelegraph(session, playerComp, aiComp, rng);
            return session;
        }

        public static PassKind ResolvePassKind(TournamentFlavor flavor, int passNumber)
        {
            if (flavor == TournamentFlavor.ImperialGrandTrials && passNumber >= 3)
                return PassKind.TacticsOratory;
            return PassKind.Combat;
        }

        public static float ComputeSweetSpotHalfWidth(TournamentCompetitor comp, TournamentFlavor flavor, PassKind passKind)
        {
            if (comp == null) return 0.12f;
            float statBonus;
            if (passKind == PassKind.TacticsOratory)
            {
                statBonus = comp.diplomacy * 0.011f + comp.stewardship * 0.009f;
            }
            else
            {
                float valorWeight = flavor == TournamentFlavor.NomadicSteppeGames ? 0.015f : 0.009f;
                statBonus = comp.martial * 0.011f + comp.valor * valorWeight + comp.gearBonus;
            }
            return Clamp(0.08f + Clamp(statBonus, 0f, 0.16f), 0.08f, 0.24f);
        }

        public static float ComputeTellAccuracy(TournamentCompetitor playerComp, TournamentCompetitor aiComp)
        {
            int pM = playerComp != null ? playerComp.martial : 3;
            int pI = playerComp != null ? playerComp.intrigue : 3;
            int aI = aiComp != null ? aiComp.intrigue : 3;
            return Clamp(0.38f + pM * 0.025f + pI * 0.03f - aI * 0.02f, 0.20f, 0.92f);
        }

        public static string GetStanceLabel(PassStance stance, PassKind passKind)
        {
            if (passKind == PassKind.TacticsOratory)
            {
                switch (stance)
                {
                    case PassStance.Charge: return "Press Argument";
                    case PassStance.Feint: return "Rhetorical Pivot";
                    case PassStance.Brace: return "Cite Precedent";
                }
            }
            return stance.ToString();
        }

        /// <summary>
        /// Evaluates the stance triangle: +1 if a beats b, -1 if b beats a, 0 if tie.
        /// Charge &gt; Feint &gt; Brace &gt; Charge.
        /// </summary>
        public static int CompareStance(PassStance a, PassStance b)
        {
            if (a == b) return 0;
            if ((a == PassStance.Charge && b == PassStance.Feint) ||
                (a == PassStance.Feint && b == PassStance.Brace) ||
                (a == PassStance.Brace && b == PassStance.Charge))
                return 1;
            return -1;
        }

        public static void PrepareTelegraph(
            PassOfArmsSession session,
            TournamentCompetitor playerComp,
            TournamentCompetitor aiComp,
            Random rng)
        {
            if (session == null) return;
            if (rng == null) rng = new Random(session.tournamentId * 911 + session.boutId * 53 + session.passNumber * 7);

            session.currentPassKind = ResolvePassKind(session.flavor, session.passNumber);
            session.sweetSpotHalfWidth = ComputeSweetSpotHalfWidth(playerComp, session.flavor, session.currentPassKind);

            // Flavor-biased AI stance selection
            int roll = rng.Next(100);
            if (session.flavor == TournamentFlavor.FeudalJoust)
                session.aiIntentStance = roll < 45 ? PassStance.Charge : (roll < 78 ? PassStance.Brace : PassStance.Feint);
            else if (session.flavor == TournamentFlavor.NomadicSteppeGames)
                session.aiIntentStance = roll < 48 ? PassStance.Feint : (roll < 76 ? PassStance.Charge : PassStance.Brace);
            else
                session.aiIntentStance = (PassStance)(roll % 3);

            if (session.aiMomentum >= 2 && rng.NextDouble() < 0.40)
                session.aiIntentEffort = PassEffort.Commit;
            else if (session.flavor == TournamentFlavor.MerchantCivicGames && rng.NextDouble() < 0.35)
                session.aiIntentEffort = PassEffort.Flourish;
            else
                session.aiIntentEffort = PassEffort.Measured;

            float acc = ComputeTellAccuracy(playerComp, aiComp);
            session.telegraphIsAccurate = rng.NextDouble() <= acc;
            if (session.telegraphIsAccurate)
            {
                session.revealedStance = session.aiIntentStance;
                string stanceLabel = GetStanceLabel(session.revealedStance, session.currentPassKind);
                session.telegraphText = session.currentPassKind == PassKind.TacticsOratory
                    ? $"Tell ({acc * 100f:0}% read): {aiComp?.displayName ?? "Rival"} prepares to {stanceLabel}."
                    : $"Tell ({acc * 100f:0}% read): {aiComp?.displayName ?? "Rival"} telegraphs {stanceLabel}.";
            }
            else
            {
                session.revealedStance = (PassStance)(((int)session.aiIntentStance + 1 + rng.Next(2)) % 3);
                string hint = session.currentPassKind == PassKind.TacticsOratory ? "keeps rhetoric guarded." : "shifts subtly behind guard.";
                session.telegraphText = $"Tell ({acc * 100f:0}% read): {aiComp?.displayName ?? "Rival"} {hint}";
            }
            session.telegraphReady = true;
        }

        public static PassResolutionResult ResolvePass(
            PassOfArmsSession session,
            TournamentCompetitor playerComp,
            TournamentCompetitor aiComp,
            PassStance playerStance,
            PassEffort playerEffort,
            float timingValue,
            Random rng)
        {
            if (session == null || session.isComplete) return null;
            session.EnsureLists();
            if (!session.telegraphReady)
                PrepareTelegraph(session, playerComp, aiComp, rng);

            timingValue = Clamp(timingValue, 0f, 1f);
            PassKind passKind = session.currentPassKind;

            // Validate Commit requires Momentum >= 2 (falls back safely to Measured)
            PassEffort effPlayer = playerEffort;
            if (effPlayer == PassEffort.Commit && session.playerMomentum < 2)
                effPlayer = PassEffort.Measured;
            PassEffort effAi = session.aiIntentEffort;
            if (effAi == PassEffort.Commit && session.aiMomentum < 2)
                effAi = PassEffort.Measured;

            // 1. Stance triangle
            int cmp = CompareStance(playerStance, session.aiIntentStance);
            float pStanceDmgMult = cmp > 0 ? 1.30f : (cmp < 0 ? 0.78f : 1.00f);
            float aStanceDmgMult = cmp < 0 ? 1.30f : (cmp > 0 ? 0.78f : 1.00f);
            string stanceOutcome = cmp > 0 ? "Counter" : (cmp < 0 ? "Countered" : "Neutral");

            // 2. Timing execution grade
            float dist = Math.Abs(timingValue - session.sweetSpotCenter);
            float hw = Math.Max(0.06f, session.sweetSpotHalfWidth);
            string timingGrade;
            float pTimingDmgMult;
            float pTimingTakenMult = 1.0f;
            float pTimingFavor = 0f;
            if (dist <= hw * 0.40f)
            {
                timingGrade = "Perfect";
                pTimingDmgMult = 1.30f;
                pTimingFavor = 6f;
            }
            else if (dist <= hw)
            {
                timingGrade = "Good";
                pTimingDmgMult = 1.00f;
            }
            else if (dist <= hw * 1.70f)
            {
                timingGrade = "Glancing";
                pTimingDmgMult = 0.72f;
            }
            else
            {
                timingGrade = "Fumble";
                pTimingDmgMult = 0.45f;
                pTimingTakenMult = 1.20f;
            }

            // 3. Effort modifiers & Momentum economy
            float pEffortDmg = 1.0f, pEffortTaken = 1.0f, pFavorGain = pTimingFavor;
            switch (effPlayer)
            {
                case PassEffort.Measured:
                    pEffortTaken = 0.80f;
                    session.playerMomentum = Math.Min(MaxMomentum, session.playerMomentum + 1);
                    break;
                case PassEffort.Commit:
                    session.playerMomentum = Math.Max(0, session.playerMomentum - 2);
                    pEffortDmg = 1.55f;
                    pFavorGain += 4f;
                    break;
                case PassEffort.Flourish:
                    pEffortTaken = 1.20f;
                    pFavorGain += (timingGrade == "Perfect" || timingGrade == "Good") ? 28f : 18f;
                    break;
            }

            float aEffortDmg = 1.0f, aEffortTaken = 1.0f, aFavorGain = 0f;
            switch (effAi)
            {
                case PassEffort.Measured:
                    aEffortTaken = 0.80f;
                    session.aiMomentum = Math.Min(MaxMomentum, session.aiMomentum + 1);
                    break;
                case PassEffort.Commit:
                    session.aiMomentum = Math.Max(0, session.aiMomentum - 2);
                    aEffortDmg = 1.55f;
                    aFavorGain += 4f;
                    break;
                case PassEffort.Flourish:
                    aEffortTaken = 1.20f;
                    aFavorGain += 18f;
                    break;
            }

            // 4. Base power from Combat (Martial/Valor) or Imperial Pass 3 Oratory/Tactics (Diplomacy/Stewardship)
            float pPower = passKind == PassKind.TacticsOratory
                ? (18f + (playerComp?.diplomacy ?? 3) * 2.2f + (playerComp?.stewardship ?? 3) * 1.8f)
                : (18f + (playerComp?.martial ?? 3) * 2.2f + (playerComp?.valor ?? 3) * 1.6f);
            float aPower = passKind == PassKind.TacticsOratory
                ? (18f + (aiComp?.diplomacy ?? 3) * 2.0f + (aiComp?.stewardship ?? 3) * 1.6f)
                : (18f + (aiComp?.martial ?? 3) * 2.0f + (aiComp?.valor ?? 3) * 1.4f);

            // Government flavor bonuses
            if (session.flavor == TournamentFlavor.FeudalJoust && passKind == PassKind.Combat)
            {
                pPower *= 1.15f;
                if (playerStance == PassStance.Charge || playerStance == PassStance.Brace) pStanceDmgMult *= 1.20f;
                if (session.aiIntentStance == PassStance.Charge || session.aiIntentStance == PassStance.Brace) aStanceDmgMult *= 1.10f;
            }
            else if (session.flavor == TournamentFlavor.NomadicSteppeGames && passKind == PassKind.Combat)
            {
                if (playerStance == PassStance.Feint) pStanceDmgMult *= 1.20f;
                if (session.aiIntentStance == PassStance.Feint) aStanceDmgMult *= 1.12f;
            }

            float pDmg = (float)Math.Round(pPower * pStanceDmgMult * pEffortDmg * pTimingDmgMult * aEffortTaken, 1);
            float aiRoll = rng != null ? (0.85f + (float)rng.NextDouble() * 0.30f) : 1.0f;
            float aDmg = (float)Math.Round(aPower * aStanceDmgMult * aEffortDmg * aiRoll * pEffortTaken * pTimingTakenMult, 1);

            session.aiPoise = Math.Max(0f, session.aiPoise - pDmg);
            session.playerPoise = Math.Max(0f, session.playerPoise - aDmg);
            session.playerCrowdFavor = Clamp(session.playerCrowdFavor + pFavorGain, 0f, 100f);
            session.aiCrowdFavor = Clamp(session.aiCrowdFavor + aFavorGain, 0f, 100f);

            int passWinnerId;
            if (session.aiPoise <= 0f && session.playerPoise > 0f) passWinnerId = session.playerCharId;
            else if (session.playerPoise <= 0f && session.aiPoise > 0f) passWinnerId = session.aiCharId;
            else passWinnerId = pDmg >= aDmg ? session.playerCharId : session.aiCharId;

            if (passWinnerId == session.playerCharId) session.playerPassWins++;
            else session.aiPassWins++;

            string pStLabel = GetStanceLabel(playerStance, passKind);
            string aStLabel = GetStanceLabel(session.aiIntentStance, passKind);
            string narrative = $"Pass {session.passNumber} ({(passKind == PassKind.TacticsOratory ? "Oratory/Tactics" : "Combat")}): " +
                               $"{pStLabel}/{effPlayer} ({timingGrade}) vs {aStLabel}/{effAi} [{stanceOutcome}] → " +
                               $"Dealt {pDmg:0.#}, Took {aDmg:0.#}.";

            var res = new PassResolutionResult
            {
                passNumber = session.passNumber,
                passKind = passKind,
                playerStance = playerStance,
                playerEffort = effPlayer,
                aiStance = session.aiIntentStance,
                aiEffort = effAi,
                timingValue = timingValue,
                timingGrade = timingGrade,
                stanceOutcome = stanceOutcome,
                playerDamageDealt = pDmg,
                aiDamageDealt = aDmg,
                playerPoiseAfter = session.playerPoise,
                aiPoiseAfter = session.aiPoise,
                playerMomentumAfter = session.playerMomentum,
                aiMomentumAfter = session.aiMomentum,
                playerCrowdFavorAfter = session.playerCrowdFavor,
                aiCrowdFavorAfter = session.aiCrowdFavor,
                passWinnerCharId = passWinnerId,
                narrative = narrative
            };
            session.history.Add(res);
            session.lastPassSummary = narrative;
            session.telegraphReady = false;

            // Check Best-of-3 completion
            bool knockedOut = session.playerPoise <= 0f || session.aiPoise <= 0f;
            if (knockedOut || session.playerPassWins >= 2 || session.aiPassWins >= 2 || session.passNumber >= 3)
            {
                session.isComplete = true;
                if (session.playerPassWins != session.aiPassWins)
                    session.winnerCharId = session.playerPassWins > session.aiPassWins ? session.playerCharId : session.aiCharId;
                else if (session.playerPoise != session.aiPoise)
                    session.winnerCharId = session.playerPoise > session.aiPoise ? session.playerCharId : session.aiCharId;
                else
                    session.winnerCharId = session.playerCrowdFavor >= session.aiCrowdFavor ? session.playerCharId : session.aiCharId;
            }
            else
            {
                session.passNumber++;
                PrepareTelegraph(session, playerComp, aiComp, rng);
            }

            return res;
        }

        public static PassOfArmsSession AutoResolveBout(
            TournamentState tournament,
            TournamentBout bout,
            TournamentCompetitor playerComp,
            TournamentCompetitor aiComp,
            Random rng)
        {
            if (rng == null) rng = new Random(tournament.tournamentId * 419 + bout.boutId * 29 + 3);
            PassOfArmsSession session = CreateSession(tournament, bout, playerComp, aiComp, rng);
            if (session == null) return null;

            while (!session.isComplete)
            {
                PassStance pStance = session.telegraphIsAccurate
                    ? CounterFor(session.revealedStance)
                    : (PassStance)rng.Next(3);
                PassEffort pEffort = session.playerMomentum >= 2
                    ? PassEffort.Commit
                    : (session.flavor == TournamentFlavor.MerchantCivicGames && rng.NextDouble() < 0.45
                        ? PassEffort.Flourish
                        : PassEffort.Measured);

                float skillFactor = session.currentPassKind == PassKind.TacticsOratory
                    ? Clamp((playerComp.diplomacy + playerComp.stewardship) / 24f, 0.2f, 0.95f)
                    : Clamp((playerComp.martial + playerComp.valor) / 24f, 0.2f, 0.95f);
                float jitter = ((float)rng.NextDouble() - 0.5f) * (1f - skillFactor * 0.6f) * 0.45f;
                float timing = Clamp(0.50f + jitter, 0.05f, 0.95f);

                ResolvePass(session, playerComp, aiComp, pStance, pEffort, timing, rng);
            }
            return session;
        }

        private static PassStance CounterFor(PassStance st)
        {
            switch (st)
            {
                case PassStance.Charge: return PassStance.Brace;
                case PassStance.Feint: return PassStance.Charge;
                default: return PassStance.Feint;
            }
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
