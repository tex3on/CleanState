using System.IO;
using GS.Core;
using NUnit.Framework;
using UnityEngine;

namespace GS.Tests
{
    /// <summary>Window > General > Test Runner > EditMode > Run All. No Play mode needed.</summary>
    public class CoreTests
    {
        static string DataRoot { get { return Path.Combine(Application.streamingAssetsPath, "Data"); } }

        static Simulation NewSim(string scenario)
        {
            var db = DataLoader.LoadDatabase(DataRoot);
            MapData map;
            var sc = DataLoader.LoadScenario(DataRoot, scenario, out map);
            return ScenarioBuilder.StartGame(db, ScenarioBuilder.Build(db, sc, map), sc);
        }

        [Test]
        public void HexDistanceAndNeighbors()
        {
            var g = new HexGrid(10, 10);
            int a = g.IndexOf(3, 3);
            for (int d = 0; d < 6; d++) Assert.AreEqual(1, g.Distance(a, g.Neighbor(a, d)));
            Assert.AreEqual(4, HexCoord.Distance(new HexCoord(0, 0), new HexCoord(2, 2)));
        }

        [Test]
        public void DataHasNoErrors()
        {
            var db = DataLoader.LoadDatabase(DataRoot);
            MapData map;
            var sc = DataLoader.LoadScenario(DataRoot, "zemlya", out map);
            CollectionAssert.IsEmpty(DataValidator.Validate(db, sc));
        }

        [Test]
        public void SimulationIsDeterministic()
        {
            var a = NewSim("zemlya"); var b = NewSim("zemlya");
            for (int i = 0; i < 120; i++) { a.Tick(); b.Tick(); }
            Assert.AreEqual(SaveSystem.Checksum(a.State), SaveSystem.Checksum(b.State));
        }

        [Test]
        public void SaveLoadContinuesIdentically()
        {
            var a = NewSim("zemlya");
            for (int i = 0; i < 60; i++) a.Tick();
            var b = new Simulation(a.Db, SaveSystem.FromJson(SaveSystem.ToJson(a.State)));
            for (int i = 0; i < 60; i++) { a.Tick(); b.Tick(); }
            Assert.AreEqual(SaveSystem.Checksum(a.State), SaveSystem.Checksum(b.State));
        }

        [Test]
        public void TreatyStopsTnrFromDeclaringWar()
        {
            var sim = NewSim("zemlya");
            int tnr = sim.Cache.CountryByTag["TNR"], val = sim.Cache.CountryByTag["VAL"];
            Assert.AreEqual("treaty_forbids_war", new DeclareWarCommand { CountryIndex = tnr, Target = val }.Validate(sim));
        }
    }
}
