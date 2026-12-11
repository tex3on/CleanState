namespace GS.Core
{
    /// <summary>Executes data-driven effects (from techs, focuses, eras, laws). Add new effect types here + in DataValidator.</summary>
    public static class Effects
    {
        public static void Apply(Simulation sim, CountryState c, EffectDef e)
        {
            switch (e.Type)
            {
                case "add_money": c.Money += e.ValueFx; break;
                case "add_political_power": c.PoliticalPower += e.ValueFx; break;
                case "add_science": c.Science += e.ValueFx; break;
                case "add_manpower":
                {   // never push the pool past its cap: grant only the room left under it (cap 0 = no cap)
                    long grant = (long)e.Value, cap = Economy.PoolCap(sim, c.Index);
                    if (cap > 0) grant = System.Math.Min(grant, System.Math.Max(0, cap - c.Manpower));
                    c.Manpower += grant;
                    break;
                }
                case "add_stability": c.Stability = Fx.Clamp(c.Stability + e.ValueFx, 0, Fx.One); break;
                case "add_modifier": c.AddMod(e.Key, e.ValueFx); break;
                case "unlock_unit": c.UnlockedUnits.Add(e.Key); break;
                case "unlock_building": c.UnlockedBuildings.Add(e.Key); break;
                case "add_research_slot": c.ResearchSlots += e.Value > 0 ? (int)e.Value : 1; break;
                case "set_ideology": c.Ideology = e.Key; break;
                case "add_spirit": sim.AddSpirit(c, e.Key); break;
                case "remove_spirit": sim.RemoveSpirit(c, e.Key); break;
                case "add_building":
                    if (c.CapitalRegion >= 0)
                    {
                        var r = sim.State.Regions[c.CapitalRegion];
                        r.Buildings[e.Key] = r.BuildingCount(e.Key) + (e.Value > 0 ? (int)e.Value : 1);
                        Cycles.OnBuilding(sim, c.Index);
                        sim.Emit(SimEventType.BuildingCompleted, c.Index, c.CapitalRegion, e.Key);
                    }
                    break;
            }
        }

        /// <summary>Reverses an effect where that makes sense (used when a law is replaced).</summary>
        public static void Revert(CountryState c, EffectDef e)
        {
            if (e.Type == "add_modifier") c.AddMod(e.Key, -e.ValueFx);
        }
    }
}
