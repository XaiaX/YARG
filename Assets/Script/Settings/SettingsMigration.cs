using System;
using Newtonsoft.Json.Linq;
using YARG.Core;
using YARG.Core.Logging;
using YARG.Core.Game;

namespace YARG.Settings
{
    internal static class SettingsMigration
    {
        internal const int CURRENT_SETTINGS_SCHEMA_VERSION = 1;

        private const string SETTINGS_SCHEMA_VERSION_PROPERTY = "SettingsSchemaVersion";
        private const string LEGACY_CROWD_FX_SETTING = "UseCrowdFx";

        private const string CROWD_CHEERING_SETTING = nameof(SettingsManager.SettingContainer.UseCrowdCheering);
        private const string CROWD_IDLE_SETTING = nameof(SettingsManager.SettingContainer.UseCrowdIdle);
        private const string STAR_POWER_CLAPS_SETTING = nameof(SettingsManager.SettingContainer.UseStarPowerClaps);
        private const string PERFORMANCE_CLAPS_SETTING = nameof(SettingsManager.SettingContainer.UsePerformanceClaps);
        private const string REVERB_IMPLEMENTATION_SETTING =
            nameof(SettingsManager.SettingContainer.ReverbImplementation);

        private enum LegacyCrowdFxMode
        {
            Disabled = 0,
            StarpowerClapsOnly = 1,
            Enabled = 2
        }

        internal static JObject Migrate(JObject settings, out bool canSave)
        {
            canSave = true;

            if (!TryGetSettingsSchemaVersion(settings, out var version))
            {
                canSave = false;
                YargLogger.LogWarning("Settings file has an invalid schema version and will not be saved.");
                return settings;
            }

            if (version > CURRENT_SETTINGS_SCHEMA_VERSION)
            {
                canSave = false;
                YargLogger.LogFormatWarning(
                    "Settings file uses unsupported schema version {0} and will not be saved.", version);
                return settings;
            }

            while (version < CURRENT_SETTINGS_SCHEMA_VERSION)
            {
                switch (version)
                {
                    case 0:
                        MigrateSettingsV0ToV1(settings);
                        version = 1;
                        break;
                    default:
                        canSave = false;
                        YargLogger.LogFormatWarning(
                            "Settings file has no migration for schema version {0} and will not be saved.", version);
                        return settings;
                }
            }

            // Compatibility for the short-lived branch toggle, independent of schema.
            if (!settings.ContainsKey(nameof(SettingsManager.SettingContainer.EliteFlamLayout)) &&
                settings.TryGetValue("AlternateEliteFlamLayout", out var alternate) &&
                alternate.Type == JTokenType.Boolean)
            {
                settings[nameof(SettingsManager.SettingContainer.EliteFlamLayout)] =
                    (int) (alternate.Value<bool>() ? DrumFlamLayout.Bucket : DrumFlamLayout.V);
            }
            settings.Remove("AlternateEliteFlamLayout");

            // Earlier pulsing shadows shared the exposed minimum, including custom settings.
            const string shadowMinimum = nameof(SettingsManager.SettingContainer.EliteOpenHatShadowMinimum);
            if (!settings.ContainsKey(shadowMinimum) &&
                settings.TryGetValue(nameof(SettingsManager.SettingContainer.EliteOpenHatGlowMinimum), out var oldMinimum))
            {
                settings[shadowMinimum] = oldMinimum.DeepClone();
            }
            if (settings.TryGetValue("EliteDrumSurface", out var oldFinish))
            {
                string value = oldFinish.ToString();
                bool swapped = value == "1" || value == "Swapped";
                bool matte = value == "2" || value == "MatteHead";
                settings["EliteDrumHeadFinish"] ??=
                    matte ? "Matte" : swapped ? "Glass" : "InnerPulse";
                settings[nameof(SettingsManager.SettingContainer.EliteDrumShellFinish)] ??=
                    (int)(swapped || matte ? EliteShellFinish.InnerPulse : EliteShellFinish.Glass);
                settings.Remove("EliteDrumSurface");
            }
            MigrateEliteHeadZones(settings);
            MigrateDoubleKickWarning(settings);
            SetCurrentSchemaVersion(settings);
            return settings;
        }

        private static void MigrateEliteHeadZones(JObject settings)
        {
            var head = settings["EliteDrumHeadFinish"];
            var colored = settings["EliteDrumColoredHeadFinish"];
            var swapped = settings["EliteGemColorInCenter"];
            if (head == null && colored == null && swapped == null) return;

            var headFinish = head?.ToString() switch
            {
                "1" or "Glass" => EliteHeadFinish.Glass,
                "2" or "3" or "Matte" or "MattePulse" => EliteHeadFinish.Matte,
                "4" or "Flat" => EliteHeadFinish.Flat,
                _ => EliteHeadFinish.InnerPulse
            };
            var coloredFinish = colored?.ToString() switch
            {
                "1" or "Flat" => EliteHeadFinish.Flat,
                "2" or "Glass" => EliteHeadFinish.Glass,
                "3" or "InnerPulse" => EliteHeadFinish.InnerPulse,
                _ => EliteHeadFinish.Rectangular
            };
            bool gemInCenter = swapped?.Type == JTokenType.Boolean && swapped.Value<bool>();
            // Old nightlies serialized factory choices alongside user overrides.
            // Let an untouched pair inherit the new zone defaults on deserialization.
            bool factoryPair = !gemInCenter && (head?.ToString() is null or "0" or "InnerPulse") &&
                (colored?.ToString() is null or "0" or "Rectangular");
            if (!factoryPair)
            {
                settings[nameof(SettingsManager.SettingContainer.EliteDrumInnerCircleFinish)] ??= (int)(gemInCenter ? coloredFinish : headFinish);
                settings[nameof(SettingsManager.SettingContainer.EliteDrumOuterRingFinish)] ??= (int)(gemInCenter ? headFinish : coloredFinish);
            }
            settings.Remove("EliteDrumHeadFinish");
            settings.Remove("EliteDrumColoredHeadFinish");
            settings.Remove("EliteGemColorInCenter");
        }

        private static void MigrateDoubleKickWarning(JObject settings)
        {
            const string oldStyle = "EliteDoubleKickWarningStyle";
            const string oldGate = "EliteDoubleKickFlamesRequireFullMultiplier";
            if (!Enum.TryParse(settings[oldStyle]?.ToString(), true, out DoubleKickWarningStyle style))
                return;

            const string edges = nameof(SettingsManager.SettingContainer.EliteKickEdges);
            const string beaters = nameof(SettingsManager.SettingContainer.EliteKickBeaters);
            settings[edges] ??= (int)(style switch
            {
                DoubleKickWarningStyle.EmberTrails or DoubleKickWarningStyle.EmberTrailsAndFlames => EliteKickEdgeCue.Embers,
                DoubleKickWarningStyle.BeaterFlames or DoubleKickWarningStyle.Off => EliteKickEdgeCue.Off,
                _ => EliteKickEdgeCue.Rails
            });
            settings[beaters] ??= (int)(style switch
            {
                DoubleKickWarningStyle.BeaterFlames => EliteKickBeaterCue.Always,
                DoubleKickWarningStyle.EmberTrailsAndFlames => settings[oldGate]?.Type == JTokenType.Boolean &&
                    !settings[oldGate].Value<bool>() ? EliteKickBeaterCue.Always : EliteKickBeaterCue.FullMultiplier,
                _ => EliteKickBeaterCue.Off
            });
            settings.Remove(oldStyle);
            settings.Remove(oldGate);
        }

        internal static void SetCurrentSchemaVersion(JObject settings)
        {
            settings[SETTINGS_SCHEMA_VERSION_PROPERTY] = CURRENT_SETTINGS_SCHEMA_VERSION;
        }

        private static bool TryGetSettingsSchemaVersion(JObject settings, out int version)
        {
            version = 0;

            if (!settings.TryGetValue(SETTINGS_SCHEMA_VERSION_PROPERTY, out var token))
            {
                return true;
            }

            if (!TryGetInteger(token, out var rawVersion) || rawVersion < 0 || rawVersion > int.MaxValue)
            {
                return false;
            }

            version = (int) rawVersion;
            return true;
        }

        private static void MigrateSettingsV0ToV1(JObject settings)
        {
            MigrateLegacyCrowdSettings(settings);
            MigrateLegacyReverbImplementation(settings);
        }

        private static void MigrateLegacyCrowdSettings(JObject settings)
        {
            if (!TryGetLegacyCrowdFxMode(settings, out var crowdFxMode))
            {
                return;
            }

            SetIfMissing(settings, CROWD_CHEERING_SETTING, crowdFxMode == LegacyCrowdFxMode.Enabled);
            SetIfMissing(settings, CROWD_IDLE_SETTING, crowdFxMode == LegacyCrowdFxMode.Enabled);
            SetIfMissing(settings, STAR_POWER_CLAPS_SETTING, crowdFxMode != LegacyCrowdFxMode.Disabled);
            SetIfMissing(settings, PERFORMANCE_CLAPS_SETTING, crowdFxMode == LegacyCrowdFxMode.Enabled);
            settings.Remove(LEGACY_CROWD_FX_SETTING);
        }

        private static void SetIfMissing(JObject settings, string propertyName, bool value)
        {
            if (!settings.ContainsKey(propertyName))
            {
                settings[propertyName] = value;
            }
        }

        private static bool TryGetLegacyCrowdFxMode(JObject settings, out LegacyCrowdFxMode mode)
        {
            mode = default;

            if (!settings.TryGetValue(LEGACY_CROWD_FX_SETTING, out var token))
            {
                return false;
            }

            if (token.Type != JTokenType.Integer && token.Type != JTokenType.String)
            {
                return false;
            }

            return Enum.TryParse(token.ToString(), true, out mode) &&
                mode is LegacyCrowdFxMode.Disabled or LegacyCrowdFxMode.StarpowerClapsOnly or LegacyCrowdFxMode.Enabled;
        }

        private static void MigrateLegacyReverbImplementation(JObject settings)
        {
            if (!settings.TryGetValue(REVERB_IMPLEMENTATION_SETTING, out var token) ||
                !TryGetInteger(token, out var raw))
            {
                return;
            }

            if (raw is (int) ReverbMode.Performance or (int) ReverbMode.Quality)
            {
                return;
            }

            settings[REVERB_IMPLEMENTATION_SETTING] = (int) ReverbMode.Performance;
        }

        private static bool TryGetInteger(JToken token, out long value)
        {
            value = 0;

            if (token.Type != JTokenType.Integer)
            {
                return false;
            }

            value = (long) token;
            return true;
        }
    }
}
