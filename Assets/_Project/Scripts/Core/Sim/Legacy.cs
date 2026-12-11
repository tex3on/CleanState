using System;
using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Legacy cards (week 2 batch, item 6). At the end of a cycle every country is offered three cards weighted to its play style (two of its own style,
    /// at least one of another); it keeps at most Rules.LegacyMaxCards, a new one past that replaces one it chooses (the AI: its oldest).
    /// The legacy belongs to the COUNTRY (CountryState.Legacy) and is applied at every reset (Cycles.ApplyStart); a few cards act during play
    /// (Revanche in combat, Old Trenches on battlefield scars, Peacemaker on tension and peace deals, Old Oaths when a war starts).
    /// Every card has one plus and one minus; all numbers are in rules.json (legacy*).
    /// The catalogue (ids, styles, which code path) lives here because each card is its own rule; the numbers do not.
    /// </summary>
    public static class Legacy
    {
        public const string Conqueror = "conqueror", Builder = "builder", Diplomat = "diplomat";
        public static readonly string[] Styles = { Conqueror, Builder, Diplomat };

        public const string Veterans = "legacy_veterans", OldTrenches = "legacy_old_trenches", Revanche = "legacy_revanche";
        public const string Factories = "legacy_factories", OldRoads = "legacy_old_roads", Granaries = "legacy_granaries";
        public const string OldOaths = "legacy_old_oaths", Peacemaker = "legacy_peacemaker", TrustedName = "legacy_trusted_name";

        /// <summary>All cards in catalogue order (three per style).</summary>
        public static readonly string[] Cards = { Veterans, OldTrenches, Revanche, Factories, OldRoads, Granaries, OldOaths, Peacemaker, TrustedName };

        public static string StyleOf(string card)
        {
            int i = Array.IndexOf(Cards, card);
            return i < 0 ? null : Styles[i / 3];
        }

        public static bool Has(CountryState c, string card) { return Find(c, card) != null; }
        public static LegacyCard Find(CountryState c, string card)
        {
            if (c == null) return null;
            foreach (var l in c.Legacy) if (l.Id == card) return l;
            return null;
        }

        // ------------------------------------------------------------------ play style
        /// <summary>
        /// The play style of a cycle: conquest = regions conquered x legacyStyleConquer, building = buildings finished x legacyStyleBuild,
        /// diplomacy = (peace deals signed + alliances formed) x legacyStyleDiplomat; the largest wins (ties: conqueror, builder, diplomat).
        /// </summary>
        public static string DetectStyle(RulesDef r, CycleCountryStats st)
        {
            if (st == null) return Builder;
            double conquer = st.RegionsConquered * r.LegacyStyleConquer;
            double build = st.Buildings * r.LegacyStyleBuild;
            double diplo = (st.PeaceDeals + st.Alliances) * r.LegacyStyleDiplomat;
            // compare in Fx so no floating point decides (the inputs are small ints times authored doubles)
            long c = Fx.FromDouble(conquer), b = Fx.FromDouble(build), d = Fx.FromDouble(diplo);
            if (c >= b && c >= d && c > 0) return Conqueror;
            if (b >= d && b > 0) return Builder;
            if (d > 0) return Diplomat;
            return Builder;   // a cycle with nothing at all: the quiet country builds
        }

        // ------------------------------------------------------------------ offers
        /// <summary>
        /// Three cards for a country: up to two of its style and at least one of another style, none it already holds, none that has nothing to point at
        /// (Revanche without a country that took our regions, Old Oaths without a neighbour). Order: own style first. Uses State.Rng (deterministic).
        /// </summary>
        public static LegacyOffer MakeOffer(Simulation sim, int country, string style, int revancheTarget, int oathPartner)
        {
            var s = sim.State; var c = s.Countries[country];
            var offer = new LegacyOffer { Country = country, Style = style, RevancheTarget = revancheTarget, OathPartner = oathPartner };
            var own = new List<string>(); var other = new List<string>();
            foreach (var id in Cards)
            {
                if (Has(c, id)) continue;
                if (id == Revanche && revancheTarget < 0) continue;
                if (id == OldOaths && oathPartner < 0) continue;
                (StyleOf(id) == style ? own : other).Add(id);
            }
            Shuffle(s.Rng, own); Shuffle(s.Rng, other);
            for (int i = 0; i < own.Count && offer.Cards.Count < 2; i++) offer.Cards.Add(own[i]);
            int ownTaken = offer.Cards.Count;
            for (int i = 0; i < other.Count && offer.Cards.Count < 3; i++) offer.Cards.Add(other[i]);
            for (int i = ownTaken; i < own.Count && offer.Cards.Count < 3; i++) offer.Cards.Add(own[i]);   // too few others: fill with own style
            return offer;
        }

        static void Shuffle(DeterministicRandom rng, List<string> list)
        {
            for (int i = list.Count - 1; i > 0; i--) { int j = rng.Range(0, i + 1); var t = list[i]; list[i] = list[j]; list[j] = t; }
        }

        /// <summary>The AI's choice: the first card of the offer (own style comes first); when it already holds the maximum, it gives up its oldest card.</summary>
        public static void AiChoose(Simulation sim, LegacyOffer offer, out string card, out string replace)
        {
            var c = sim.State.Countries[offer.Country];
            card = offer.Cards.Count > 0 ? offer.Cards[0] : null;
            replace = c.Legacy.Count >= sim.Db.Rules.LegacyMaxCards && c.Legacy.Count > 0 ? c.Legacy[0].Id : null;
        }

        /// <summary>Error key or null for "country takes card, giving up replace" (the rules of ChooseLegacyCommand).</summary>
        public static string ValidateChoice(Simulation sim, int country, string card, string replace)
        {
            var s = sim.State;
            if (!s.CycleOver) return "cycle_not_over";
            var offer = OfferOf(s, country);
            if (offer == null) return "no_offer";
            if (card == null || !offer.Cards.Contains(card)) return "card_not_offered";
            var c = s.Countries[country];
            if (c.Legacy.Count >= sim.Db.Rules.LegacyMaxCards)
            {
                if (replace == null) return "legacy_full";
                if (!Has(c, replace)) return "card_not_held";
            }
            else if (replace != null && !Has(c, replace)) return "card_not_held";
            return null;
        }

        /// <summary>Takes the card (and drops `replace`), books it in the last cycle record and removes the offer.</summary>
        public static void ApplyChoice(Simulation sim, int country, string card, string replace)
        {
            var s = sim.State; var c = s.Countries[country]; var offer = OfferOf(s, country);
            if (replace != null) { var old = Find(c, replace); if (old != null) c.Legacy.Remove(old); }
            int target = card == Revanche ? offer.RevancheTarget : (card == OldOaths ? offer.OathPartner : -1);
            c.Legacy.Add(new LegacyCard { Id = card, Target = target, Cycle = s.CycleNumber });
            if (s.CycleHistory.Count > 0)
            {
                var rec = s.CycleHistory[s.CycleHistory.Count - 1];
                if (country < rec.Countries.Count) { rec.Countries[country].Card = card; rec.Countries[country].Replaced = replace; }
            }
            s.LegacyOffers.Remove(offer);
            sim.Emit(SimEventType.Message, country, -1, "legacy:" + card);
        }

        public static LegacyOffer OfferOf(GameState s, int country)
        {
            foreach (var o in s.LegacyOffers) if (o.Country == country) return o;
            return null;
        }

        // ------------------------------------------------------------------ effects during play
        /// <summary>Attack multiplier of `attacker` against divisions of `defender`: Revanche against its target, else 1.</summary>
        public static long AttackFactor(Simulation sim, int attacker, int defender)
        {
            var l = Find(sim.Country(attacker), Revanche);
            return l != null && l.Target == defender ? Fx.One + Fx.FromDouble(sim.Db.Rules.LegacyRevancheAttack) : Fx.One;
        }

        /// <summary>The war score a country can spend in a peace deal: its side's score, less legacyPeacemakerWarScore for a Peacemaker.</summary>
        public static long DealScore(Simulation sim, int issuer, long score)
        {
            return Has(sim.Country(issuer), Peacemaker) ? Fx.Mul(score, Fx.One + Fx.FromDouble(sim.Db.Rules.LegacyPeacemakerWarScore)) : score;
        }

        /// <summary>A rise of world tension while at least one living country holds Peacemaker is legacyPeacemakerTension smaller (it does not stack).</summary>
        public static long TensionRise(Simulation sim, long amount)
        {
            if (amount <= 0) return amount;
            foreach (var c in sim.State.Countries)
                if (c.Alive && Has(c, Peacemaker)) return Fx.Mul(amount, Fx.One + Fx.FromDouble(sim.Db.Rules.LegacyPeacemakerTension));
            return amount;
        }

        /// <summary>Old Oaths: the holder joins its partner's wars at once instead of waiting (the minus of the card).</summary>
        public static bool SwornTo(Simulation sim, int holder, int partner)
        {
            var l = Find(sim.Country(holder), OldOaths);
            return l != null && l.Target == partner;
        }

        /// <summary>The Old Oaths alliances end after Rules.LegacyOathsYears of the cycle: the holder leaves the alliance it shares with its partner (an alliance of two is removed).</summary>
        public static void BreakOaths(Simulation sim)
        {
            var s = sim.State;
            foreach (var c in s.Countries)
            {
                var l = Find(c, OldOaths);
                if (l == null || l.Target < 0) continue;
                for (int i = s.Alliances.Count - 1; i >= 0; i--)
                {
                    var al = s.Alliances[i];
                    if (!al.Contains(c.Index) || !al.Contains(l.Target)) continue;
                    if (al.Count <= 2) s.Alliances.RemoveAt(i); else al.Remove(c.Index);
                    sim.Cache.InvalidateNetwork();
                    sim.Emit(SimEventType.Message, c.Index, l.Target, "oaths_end");
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ effects at the start of a cycle
        /// <summary>Applies every card of every country (ascending country index, cards oldest first) right after the world was rebuilt.</summary>
        public static void ApplyStart(Simulation sim, bool[] adjacent)
        {
            var s = sim.State; var r = sim.Db.Rules; int n = s.Countries.Count;
            foreach (var c in s.Countries)
            {
                if (!c.Alive) continue;
                foreach (var l in c.Legacy)
                {
                    switch (l.Id)
                    {
                        case Veterans:
                        {
                            long xp = Fx.Clamp(Fx.FromDouble(r.LegacyVeteransExperience), 0, Fx.FromDouble(r.ExperienceMax));
                            foreach (var u in s.Units) if (u.Owner == c.Index && u.Experience < xp) u.Experience = xp;
                            for (int o = 0; o < n; o++) if (o != c.Index && adjacent[c.Index * n + o]) sim.AddRelation(c.Index, o, Round(r.LegacyVeteransOpinion));
                            break;
                        }
                        case OldTrenches: c.AddMod(Modifiers.ConstructionSpeed, Fx.FromDouble(r.LegacyTrenchesConstruction)); break;
                        case Revanche:
                            c.AddMod(Modifiers.StabilityTarget, Fx.FromDouble(r.LegacyRevancheStability));
                            c.Stability = Fx.Clamp(c.Stability + Fx.FromDouble(r.LegacyRevancheStability), 0, Fx.One);
                            break;
                        case Factories:
                        {
                            c.AddMod(Modifiers.ProductionFactor, Fx.FromDouble(r.LegacyFactoriesProduction));
                            for (int k = 0; k < r.LegacyFactoriesDivisions; k++)
                            {
                                UnitState last = null;
                                foreach (var u in s.Units) if (u.Owner == c.Index && (last == null || u.Id > last.Id)) last = u;
                                if (last != null) sim.DestroyUnit(last, "legacy");
                            }
                            break;
                        }
                        case OldRoads:
                            c.AddMod(Modifiers.MoneyFactor, Fx.FromDouble(r.LegacyRoadsIncome));
                            for (int k = 0; k < r.LegacyRoadsHubs; k++) Scars.PlaceHub(sim, c.Index, Scars.FarthestFromHubs(sim, c.Index));
                            break;
                        case Granaries:
                            c.AddMod(Modifiers.FoodFactor, Fx.FromDouble(r.LegacyGranariesFood));
                            c.AddMod(Modifiers.ManpowerGain, Fx.FromDouble(r.LegacyGranariesManpower));
                            break;
                        case OldOaths:
                            if (l.Target >= 0 && l.Target < n && l.Target != c.Index && s.Countries[l.Target].Alive && !sim.Allied(c.Index, l.Target))
                                s.Alliances.Add(new List<int> { Math.Min(c.Index, l.Target), Math.Max(c.Index, l.Target) });
                            break;
                        case Peacemaker: break;   // acts during play (TensionRise, DealScore)
                        case TrustedName:
                            for (int o = 0; o < n; o++) if (o != c.Index) sim.AddRelation(c.Index, o, Round(r.LegacyTrustedOpinion));
                            c.AddMod(Modifiers.UnitUpkeepFactor, Fx.FromDouble(r.LegacyTrustedUpkeep));
                            break;
                    }
                }
            }
        }

        static int Round(double v) { return (int)Math.Round(v); }
    }
}
