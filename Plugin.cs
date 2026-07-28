using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace HsPreferNormal
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.reqvam.hspreferNormal";
        public const string PluginName = "Prefer Normal Cards";
        public const string PluginVersion = "1.1.1";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> PreferNormalEnabled;
        internal static ConfigEntry<string> PremiumPriority;

        private void Awake()
        {
            Log = Logger;

            // Config file name must match the assembly name for Firestone's Mod Manager
            ConfigFile fsConfig = new ConfigFile(
                Path.Combine(Paths.ConfigPath, "HsPreferNormal.cfg"), true);

            // Firestone Mod Manager metadata
            fsConfig.Bind("General", "Name", PluginName);
            fsConfig.Bind("General", "Guid", PluginGuid);
            fsConfig.Bind("General", "Version", PluginVersion);
            fsConfig.Bind("General", "DownloadLink", "https://github.com/reqvamhs/hs-prefer-normal");
            fsConfig.Bind("General", "Description",
                "Deck imports and deckbuilder default to normal card copies instead of Golden/Diamond/Signature.");

            // Feature toggles (editable in BepInEx/config without rebuilding)
            PreferNormalEnabled = fsConfig.Bind("Features", "PreferNormalCopies", true,
                "When adding cards to a deck (imports, templates, clicking cards), use the PremiumPriority order below instead of the game default (Diamond, Signature, Golden, Normal).");
            PremiumPriority = fsConfig.Bind("Features", "PremiumPriority", "NORMAL",
                "Comma-separated card qualities tried in order; the first owned quality is used. " +
                "Valid values: NORMAL, GOLDEN, DIAMOND, SIGNATURE. Qualities not listed fall back to " +
                "the game default order. Example: SIGNATURE,NORMAL");

            new Harmony(PluginGuid).PatchAll();
            Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
        }
    }

    /// <summary>
    /// The game fills decks (deck-code imports, templates, manual clicks) by asking
    /// CollectionDeck.GetPreferredPremiumThatCanBeAdded(cardId), whose built-in priority is
    /// DIAMOND -> SIGNATURE -> GOLDEN -> NORMAL. This prefix walks the configured
    /// PremiumPriority order instead and uses the first quality with owned copies; if
    /// nothing in the configured order is owned, the original method runs, so decks
    /// still fill exactly as vanilla (never missing cards, craft counting unaffected).
    /// </summary>
    [HarmonyPatch(typeof(CollectionDeck), nameof(CollectionDeck.GetPreferredPremiumThatCanBeAdded))]
    public static class PreferNormalCopies
    {
        [HarmonyPrefix]
        public static bool Prefix(CollectionDeck __instance, string cardId, ref TAG_PREMIUM? __result)
        {
            if (Plugin.PreferNormalEnabled?.Value != true)
                return true;

            try
            {
                string priority = Plugin.PremiumPriority?.Value ?? "NORMAL";
                foreach (string raw in priority.Split(','))
                {
                    if (!System.Enum.TryParse(raw.Trim(), true, out TAG_PREMIUM premium) ||
                        !System.Enum.IsDefined(typeof(TAG_PREMIUM), premium))
                        continue;
                    if (__instance.CanCardBeAddedAsOwned(cardId, premium))
                    {
                        __result = premium;
                        return false; // first owned quality in the configured order wins
                    }
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"PreferNormalCopies prefix failed for '{cardId}': {e}");
            }
            return true; // nothing in the configured order owned -> game default priority
        }
    }
}
