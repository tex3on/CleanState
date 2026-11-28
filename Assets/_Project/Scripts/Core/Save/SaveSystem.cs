using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;

namespace GS.Core
{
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
        public static GameState FromJson(string json) { return JsonConvert.DeserializeObject<GameState>(json, Settings); }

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
