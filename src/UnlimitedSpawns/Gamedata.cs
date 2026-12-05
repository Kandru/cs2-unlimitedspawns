using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace UnlimitedSpawns
{
    public partial class UnlimitedSpawns
    {
        private const string GamedataResourcePrefix = "gamedata.";
        private const string CollisionRulesChangedKey = "CBaseEntity_CollisionRulesChanged";

        private static readonly Regex GamedataKeyPattern = new(
            "^[A-Za-z0-9_-]+$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly JsonSerializerOptions GamedataJsonOptions = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private readonly Dictionary<string, LoadedGameData> _gamedataEntries =
            new(StringComparer.Ordinal);

        private readonly List<GamedataUpdate> _gamedataUpdates = new();

        private readonly record struct GamedataUpdate(string Path, string Reason);

        /// <summary>
        /// Install the gamedata entries embedded in this plugin into the CounterStrikeSharp
        /// gamedata directory, one file per key. Existing files are only replaced when the
        /// embedded entry is newer, so updated or manually fixed gamedata is preserved.
        /// </summary>
        private void InstallGamedata()
        {
            _gamedataEntries.Clear();
            _gamedataUpdates.Clear();

            string gamedataDirectory;
            try
            {
                gamedataDirectory = Path.Combine(Application.RootDirectory, "gamedata");
            }
            catch (Exception ex)
            {
                LogError(
                    ex,
                    "Failed to resolve the CounterStrikeSharp gamedata directory; " +
                    "gamedata entries will not be installed.");
                return;
            }

            Assembly assembly = typeof(UnlimitedSpawns).Assembly;
            bool restartRequired = false;

            foreach (string resourceName in assembly.GetManifestResourceNames())
            {
                if (resourceName.StartsWith(GamedataResourcePrefix, StringComparison.Ordinal) &&
                    resourceName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    restartRequired |=
                        InstallGamedataResource(assembly, resourceName, gamedataDirectory);
                }
            }

            if (_gamedataEntries.Count == 0)
            {
                LogWarning(
                    "No embedded gamedata entries were found; collision changes may not work.");
                return;
            }

            if (restartRequired)
            {
                string updatedFiles = string.Join(
                    ", ",
                    _gamedataUpdates.Select(
                        update => $"{update.Path} ({update.Reason})"));

                LogInfo(
                    "Updated {GamedataUpdateCount} gamedata file(s): {UpdatedFiles}. " +
                    "Stopping the server so CounterStrikeSharp loads the updated " +
                    "gamedata on the next start.",
                    _gamedataUpdates.Count,
                    updatedFiles);
                Server.NextWorldUpdate(() => Server.ExecuteCommand("quit"));
            }
        }

        private bool InstallGamedataResource(
            Assembly assembly,
            string resourceName,
            string gamedataDirectory)
        {
            bool restartRequired = false;

            try
            {
                using Stream? stream = assembly.GetManifestResourceStream(resourceName);
                if (stream == null)
                {
                    LogWarning(
                        "Embedded gamedata resource {ResourceName} could not be opened.",
                        resourceName);
                    return false;
                }

                Dictionary<string, LoadedGameData>? entries =
                    JsonSerializer.Deserialize<Dictionary<string, LoadedGameData>>(stream);
                if (entries == null)
                {
                    LogWarning(
                        "Embedded gamedata resource {ResourceName} is empty.",
                        resourceName);
                    return false;
                }

                foreach (KeyValuePair<string, LoadedGameData> entry in entries)
                {
                    if (!GamedataKeyPattern.IsMatch(entry.Key))
                    {
                        LogWarning(
                            "Ignoring gamedata key {Key} from {ResourceName}; keys may only " +
                            "contain letters, digits, hyphens, and underscores.",
                            entry.Key,
                            resourceName);
                        continue;
                    }

                    restartRequired |=
                        InstallGamedataEntry(gamedataDirectory, entry.Key, entry.Value);
                }
            }
            catch (Exception ex)
            {
                LogError(ex, $"Failed to read embedded gamedata resource {resourceName}.");
            }

            return restartRequired;
        }

        private bool InstallGamedataEntry(
            string gamedataDirectory,
            string key,
            LoadedGameData embeddedEntry)
        {
            string outputPath = Path.Combine(gamedataDirectory, key + ".json");
            string updateReason;

            if (TryReadGamedataEntry(outputPath, key, out LoadedGameData? installedEntry))
            {
                if (AreEquivalent(installedEntry!, embeddedEntry))
                {
                    _gamedataEntries[key] = installedEntry!;
                    LogDebug(
                        "Gamedata entry {Key} is already up to date at {Path}.",
                        key,
                        outputPath);
                    return false;
                }

                if (!IsEmbeddedNewer(outputPath))
                {
                    _gamedataEntries[key] = installedEntry!;
                    LogInfo(
                        "Keeping newer installed gamedata entry {Key} from {Path}.",
                        key,
                        outputPath);
                    return false;
                }

                updateReason = "embedded entry is newer than the installed file";
            }
            else if (File.Exists(outputPath))
            {
                LogWarning(
                    "Installed gamedata file {Path} could not be read; replacing it.",
                    outputPath);
                updateReason = "installed file could not be read";
            }
            else
            {
                updateReason = "file did not exist";
            }

            _gamedataEntries[key] = embeddedEntry;

            try
            {
                Directory.CreateDirectory(gamedataDirectory);
                File.WriteAllText(outputPath, SerializeGamedataFile(key, embeddedEntry));
                _gamedataUpdates.Add(new GamedataUpdate(outputPath, updateReason));
                LogInfo(
                    "Installed gamedata entry {Key} at {Path} because {Reason}.",
                    key,
                    outputPath,
                    updateReason);
                return true;
            }
            catch (Exception ex)
            {
                LogError(ex, $"Failed to install gamedata entry {key} at {outputPath}.");
                return false;
            }
        }

        private static bool TryReadGamedataEntry(
            string path,
            string key,
            out LoadedGameData? entry)
        {
            entry = null;

            try
            {
                if (!File.Exists(path))
                {
                    return false;
                }

                Dictionary<string, LoadedGameData>? entries =
                    JsonSerializer.Deserialize<Dictionary<string, LoadedGameData>>(
                        File.ReadAllText(path));

                return entries != null && entries.TryGetValue(key, out entry);
            }
            catch
            {
                return false;
            }
        }

        private static bool AreEquivalent(LoadedGameData left, LoadedGameData right) =>
            string.Equals(
                JsonSerializer.Serialize(left, GamedataJsonOptions),
                JsonSerializer.Serialize(right, GamedataJsonOptions),
                StringComparison.Ordinal);

        private bool IsEmbeddedNewer(string installedPath)
        {
            string sourcePath = ModulePath;

            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                sourcePath = typeof(UnlimitedSpawns).Assembly.Location;
            }

            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                return true;
            }

            return File.GetLastWriteTimeUtc(sourcePath) >=
                File.GetLastWriteTimeUtc(installedPath);
        }

        private static string SerializeGamedataFile(string key, LoadedGameData entry) =>
            JsonSerializer.Serialize(
                new Dictionary<string, LoadedGameData> { [key] = entry },
                GamedataJsonOptions);

        /// <summary>
        /// Resolve an offset from the gamedata entry selected for this server session. This avoids
        /// relying on CounterStrikeSharp having loaded the files installed into its gamedata folder.
        /// </summary>
        /// <returns>The platform offset, or <c>-1</c> when it is unavailable.</returns>
        private int GetGamedataOffset(string key)
        {
            if (!_gamedataEntries.TryGetValue(key, out LoadedGameData? entry))
            {
                LogWarning("Gamedata entry {Key} is unavailable.", key);
                return -1;
            }

            if (entry.Offsets == null)
            {
                LogWarning("Gamedata entry {Key} does not contain offsets.", key);
                return -1;
            }

            int offset = RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                ? entry.Offsets.Linux
                : entry.Offsets.Windows;

            if (offset < 0)
            {
                LogWarning("Gamedata entry {Key} contains an invalid offset {Offset}.", key, offset);
                return -1;
            }

            return offset;
        }
    }
}
