using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;

namespace GS.Core
{
    /// <summary>The save was written by another format version. Old saves are rejected on purpose (commanders and training are new state).</summary>
    public sealed class SaveVersionException : System.Exception
    {
        public readonly int SaveVersion, ExpectedVersion;
        public SaveVersionException(int saveVersion, int expected)
            : base("This save has format version " + saveVersion + " but the game needs version " + expected + ". Saves from older builds cannot be loaded; start a new game.")
        { SaveVersion = saveVersion; ExpectedVersion = expected; }
    }

    /// <summary>
    /// Save = the whole GameState as JSON, gzip-compressed (.gsave). Definitions are NOT saved:
    /// they are loaded from data, so balance patches apply to old saves (like Paradox games).
    /// </summary>
    public static class SaveSystem
    {
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            Formatting = Formatting.None
        };

        public static string ToJson(GameState state) { return JsonConvert.SerializeObject(state, Settings); }
        /// <summary>Throws SaveVersionException for a save written by an older (or newer) format: those cannot be loaded, the message says why.</summary>
        public static GameState FromJson(string json)
        {
            var state = JsonConvert.DeserializeObject<GameState>(json, Settings);
            if (state == null) throw new InvalidDataException("The save file is empty or damaged.");
            if (state.Version != GameState.CurrentVersion)
                throw new SaveVersionException(state.Version, GameState.CurrentVersion);
            return state;
        }

        public static void Save(GameState state, string path)
        {
            var bytes = Encoding.UTF8.GetBytes(ToJson(state));
            using (var file = File.Create(path))
            using (var gz = new GZipStream(file, CompressionMode.Compress)) gz.Write(bytes, 0, bytes.Length);
        }

        public static GameState Load(string path)
        {
            using (var file = File.OpenRead(path))
            using (var gz = new GZipStream(file, CompressionMode.Decompress))
            using (var reader = new StreamReader(gz, Encoding.UTF8)) return FromJson(reader.ReadToEnd());
        }

        /// <summary>FNV-1a hash of the serialized state. Two machines with the same hash are in sync (lockstep desync check).</summary>
        public static ulong Checksum(GameState state)
        {
            ulong h = 1469598103934665603UL;
            foreach (char ch in ToJson(state)) { h ^= ch; h *= 1099511628211UL; }
            return h;
        }
    }
}
