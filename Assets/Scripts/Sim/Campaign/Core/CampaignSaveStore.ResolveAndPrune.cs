using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        public const int MaxChronicleEntries = 300;

        /// <summary>
        /// Phase 2 of save/load: resolves cross-references across captives, universities,
        /// ghost markers, decoys, active tournaments, and regiment bindings after all core
        /// entity lists and lookup caches are built.
        /// </summary>
        public static void ResolveLoadedCrossReferences(CampaignState s)
        {
            if (s == null) return;

            var validLordIds = new HashSet<int>();
            if (s.lords != null)
            {
                for (int i = 0; i < s.lords.Count; i++)
                    if (s.lords[i] != null && s.lords[i].id > 0) validLordIds.Add(s.lords[i].id);
            }

            var validFiefIds = new HashSet<int>();
            if (s.fiefs != null)
            {
                for (int i = 0; i < s.fiefs.Count; i++)
                    if (s.fiefs[i] != null && s.fiefs[i].fiefId > 0) validFiefIds.Add(s.fiefs[i].fiefId);
            }

            if (s.dynasty == null) return;

            // 1. Captives: deactivate records pointing to missing/dead characters, validate holding fief
            if (s.dynasty.captives != null)
            {
                for (int i = 0; i < s.dynasty.captives.Count; i++)
                {
                    CaptivityRecord rec = s.dynasty.captives[i];
                    if (rec == null) continue;
                    if (rec.isActive)
                    {
                        DynastyCharacter ch = s.dynasty.GetCharacter(rec.captiveCharId);
                        if (ch == null || !ch.isAlive)
                        {
                            rec.isActive = false;
                            rec.releasedDay = s.totalDays;
                            continue;
                        }
                        if (rec.holdingFiefId > 0 && !validFiefIds.Contains(rec.holdingFiefId))
                            rec.holdingFiefId = -1;
                        if (rec.captorHouseLordId > 0 && !validLordIds.Contains(rec.captorHouseLordId))
                            rec.captorHouseLordId = -1;
                    }
                }
            }

            // 2. Universities: sanitize dangling faculty deans/chairs and foreign heir enrollments
            if (s.dynasty.universities != null)
            {
                for (int u = 0; u < s.dynasty.universities.Count; u++)
                {
                    UniversityState uni = s.dynasty.universities[u];
                    if (uni == null) continue;
                    uni.EnsureLists();
                    if (uni.faculty != null)
                    {
                        for (int f = 0; f < uni.faculty.Count; f++)
                        {
                            FacultyAppointment ap = uni.faculty[f];
                            if (ap == null || !ap.isDynastyMember) continue;
                            DynastyCharacter ch = s.dynasty.GetCharacter(ap.charId);
                            if (ch == null || !ch.isAlive)
                            {
                                ap.charId = -1;
                                ap.isDynastyMember = false;
                                ap.externalName = "Interim Lecturer";
                                ap.skillRating = Math.Max(28f, uni.prestigeTier * 8f + 16f);
                                ap.dailyWage = ap.role == FacultyRole.Dean ? 10f : 6f;
                            }
                        }
                    }
                    if (uni.foreignHeirs != null)
                    {
                        for (int h = uni.foreignHeirs.Count - 1; h >= 0; h--)
                        {
                            ForeignHeirEnrollment fe = uni.foreignHeirs[h];
                            DynastyCharacter st = fe != null ? s.dynasty.GetCharacter(fe.studentCharId) : null;
                            if (st == null || !st.isAlive)
                                uni.foreignHeirs.RemoveAt(h);
                        }
                    }
                }
            }

            // 3. Intel Ghost Markers & Decoys: drop expired or orphaned entries
            if (s.dynasty.intel?.snapshots != null)
            {
                for (int i = 0; i < s.dynasty.intel.snapshots.Count; i++)
                {
                    FactionIntelSnapshot sn = s.dynasty.intel.snapshots[i];
                    if (sn == null) continue;
                    if (sn.ghostMarkers != null)
                    {
                        for (int g = sn.ghostMarkers.Count - 1; g >= 0; g--)
                        {
                            ArmyGhostMarker gm = sn.ghostMarkers[g];
                            bool badLord = gm == null || (gm.lordId > 0 && !validLordIds.Contains(gm.lordId));
                            bool tooOld = gm != null && (s.totalDays - gm.lastSeenDay) > CampaignIntelEngine.GhostMarkerMaxAgeDays;
                            if (badLord || tooOld) sn.ghostMarkers.RemoveAt(g);
                        }
                    }
                    if (sn.decoys != null)
                    {
                        for (int d = sn.decoys.Count - 1; d >= 0; d--)
                        {
                            DecoyArmyIntel dc = sn.decoys[d];
                            bool badFief = dc != null && dc.fakeFiefId > 0 && !validFiefIds.Contains(dc.fakeFiefId);
                            if (dc == null || dc.expiresOnDay < s.totalDays || badFief)
                                sn.decoys.RemoveAt(d);
                        }
                    }
                }
            }

            // 4. Tournaments: withdraw missing/dead competitors from active brackets
            if (s.dynasty.tournaments != null)
            {
                for (int t = 0; t < s.dynasty.tournaments.Count; t++)
                {
                    TournamentState ts = s.dynasty.tournaments[t];
                    if (ts == null) continue;
                    if ((ts.status == TournamentStatus.Open || ts.status == TournamentStatus.InProgress) &&
                        ts.playerEntered && ts.enteredCharId > 0)
                    {
                        DynastyCharacter ch = s.dynasty.GetCharacter(ts.enteredCharId);
                        if (ch == null || !ch.isAlive)
                            TournamentEngine.WithdrawCharacterFromActiveTournaments(s, ts.enteredCharId);
                    }
                }
            }

            // 5. Regiment archive: validate active bindings (Fallen Regiments are always preserved!)
            if (RegimentEngine.TryGetArchive(s, out RegimentArchive archive) && archive?.activeBindings != null)
            {
                for (int i = archive.activeBindings.Count - 1; i >= 0; i--)
                {
                    RegimentSquadBinding b = archive.activeBindings[i];
                    if (b == null || !validLordIds.Contains(b.lordId) || b.regimentId <= 0)
                        archive.activeBindings.RemoveAt(i);
                }
                RegimentEngine.RebindActiveSquadsFromArchive(s, archive);
            }

            s.dynasty.InvalidateCaches();
            s.dynasty.RebuildCaches();
        }

        /// <summary>
        /// Caps DramaLog/Chronicle lengths and prunes unreferenced dead low-born NPCs.
        /// Always preserves Rulers, Dynasty members, active/named Deans, and Fallen Regiments.
        /// </summary>
        public static int PruneMultiGenHistory(CampaignState s)
        {
            if (s == null) return 0;

            if (s.chronicle != null && s.chronicle.Count > MaxChronicleEntries)
                s.chronicle.RemoveRange(0, s.chronicle.Count - MaxChronicleEntries);

            if (s.dynasty == null) return 0;

            if (s.dynasty.dramaLog != null && s.dynasty.dramaLog.Count > DynastyState.MaxDramaLogEntries)
                s.dynasty.dramaLog.RemoveRange(0, s.dynasty.dramaLog.Count - DynastyState.MaxDramaLogEntries);

            if (s.dynasty.characters == null || s.dynasty.characters.Count == 0)
                return 0;

            var protectedIds = new HashSet<int>();

            // Protect living characters, rulers, house heads, and all blood/parent/spouse links of living nobles
            for (int i = 0; i < s.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = s.dynasty.characters[i];
                if (c == null) continue;
                bool isLowBorn = c.isLocalNotable || c.isMinorSuitor;
                if (c.isAlive || c.lordId > 0 || c.isHeir || !isLowBorn)
                {
                    protectedIds.Add(c.charId);
                    if (c.fatherCharId > 0) protectedIds.Add(c.fatherCharId);
                    if (c.motherCharId > 0) protectedIds.Add(c.motherCharId);
                    if (c.spouseCharId > 0) protectedIds.Add(c.spouseCharId);
                }
            }

            // Protect active references across captivity, faculty/deans, courtships, plots, and marriages
            if (s.dynasty.captives != null)
                for (int i = 0; i < s.dynasty.captives.Count; i++)
                    if (s.dynasty.captives[i] != null && s.dynasty.captives[i].isActive)
                        protectedIds.Add(s.dynasty.captives[i].captiveCharId);

            if (s.dynasty.universities != null)
                for (int u = 0; u < s.dynasty.universities.Count; u++)
                {
                    UniversityState uni = s.dynasty.universities[u];
                    if (uni?.faculty == null) continue;
                    for (int f = 0; f < uni.faculty.Count; f++)
                        if (uni.faculty[f] != null && uni.faculty[f].charId > 0)
                            protectedIds.Add(uni.faculty[f].charId);
                }

            if (s.dynasty.courtships != null)
                for (int i = 0; i < s.dynasty.courtships.Count; i++)
                {
                    ActiveCourtshipRecord cr = s.dynasty.courtships[i];
                    if (cr == null || cr.status != CourtshipStatus.Active) continue;
                    protectedIds.Add(cr.suitorCharId);
                    protectedIds.Add(cr.prospectCharId);
                    if (cr.rivals != null)
                        for (int r = 0; r < cr.rivals.Count; r++)
                            if (cr.rivals[r] != null) protectedIds.Add(cr.rivals[r].rivalCharId);
                }

            if (s.dynasty.plots != null)
                for (int i = 0; i < s.dynasty.plots.Count; i++)
                {
                    IntriguePlot pl = s.dynasty.plots[i];
                    if (pl == null || !pl.isActive) continue;
                    protectedIds.Add(pl.plotterCharId);
                    protectedIds.Add(pl.targetCharId);
                }

            if (s.dynasty.marriages != null)
                for (int i = 0; i < s.dynasty.marriages.Count; i++)
                {
                    MarriageContract mc = s.dynasty.marriages[i];
                    if (mc == null || !mc.isActive) continue;
                    protectedIds.Add(mc.charAId);
                    protectedIds.Add(mc.charBId);
                }

            int pruned = 0;
            for (int i = s.dynasty.characters.Count - 1; i >= 0; i--)
            {
                DynastyCharacter c = s.dynasty.characters[i];
                if (c == null) { s.dynasty.characters.RemoveAt(i); continue; }
                bool isDeadLowBorn = !c.isAlive && (c.isLocalNotable || c.isMinorSuitor);
                if (isDeadLowBorn && !protectedIds.Contains(c.charId))
                {
                    s.dynasty.characters.RemoveAt(i);
                    pruned++;
                }
            }

            if (pruned > 0)
            {
                s.dynasty.InvalidateCaches();
                s.dynasty.RebuildCaches();
            }
            return pruned;
        }
    }
}
