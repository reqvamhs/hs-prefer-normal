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
        public const string PluginVersion = "1.0.1";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> PreferNormalEnabled;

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

            // Feature toggle (editable in BepInEx/config without rebuilding)
            PreferNormalEnabled = fsConfig.Bind("Features", "PreferNormalCopies", true,
                "When adding cards to a deck (imports, templates, clicking cards), prefer normal copies if owned.");

            new Harmony(PluginGuid).PatchAll();
            Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
        }
    }

    /// <summary>
    /// The game fills decks (deck-code imports, templates, manual clicks) by asking
    /// CollectionDeck.GetPreferredPremiumThatCanBeAdded(cardId), whose built-in priority is
    /// DIAMOND -> SIGNATURE -> GOLDEN -> NORMAL (verified in Assembly-CSharp IL).
    /// ReconcileOwnershipOnAdd uses it to swap imported unowned slots to owned premium copies.
    /// This prefix checks NORMAL first; if no normal copy is owned, the original method runs,
    /// so decks still fill with premium copies as a fallback (never missing cards).
    /// </summary>
    [HarmonyPatch(typeof(CollectionDeck), nameof(CollectionDeck.GetPreferredPremiumThatCanBeAdded))]
    public static class PreferNormalCopies
    {
        [HarmonyPrefix]
        public static bool Prefix(CollectionDeck __instance, string cardId, ref TAG_PREMIUM? __result)
        {
            if (!Plugin.PreferNormalEnabled.Value)
                return true;

            try
            {
                if (__instance.CanCardBeAddedAsOwned(cardId, TAG_PREMIUM.NORMAL))
                {
                    __result = TAG_PREMIUM.NORMAL;
                    return false; // skip original: normal copy owned, use it
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"PreferNormalCopies prefix failed for '{cardId}': {e}");
            }
            return true; // no normal copy owned -> original priority (diamond/signature/golden)
        }
    }
}
