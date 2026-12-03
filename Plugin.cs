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
        public const string PluginVersion = "1.2.0";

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
    /// CollectionDeck.GetPreferredPremiumThatCanBeAdded(cardId, out variantId), whose built-in
    /// priority is DIAMOND -> SIGNATURE -> GOLDEN -> NORMAL. For each quality it calls the private
    /// CanAnyVariantBeAddedAsOwned(cardId, premium, out variantId), which also picks which art
    /// variant of that quality is owned. This prefix walks the configured PremiumPriority order
    /// through that same helper, so the variant id handed back to the caller is always one the
    /// player actually owns. If nothing in the configured order is owned, the original method
    /// runs, so decks still fill exactly as vanilla (never missing cards, craft counting unaffected).
    /// </summary>
    [HarmonyPatch(typeof(CollectionDeck), nameof(CollectionDeck.GetPreferredPremiumThatCanBeAdded))]
    public static class PreferNormalCopies
    {
        private delegate bool CanAnyVariantFn(CollectionDeck deck, string cardId, TAG_PREMIUM premium, out int variantId);

        private static CanAnyVariantFn canAnyVariant;

        // Runs before Harmony resolves the target. Returning false skips the patch cleanly
        // (vanilla behaviour) instead of letting a future client signature change break imports.
        static bool Prepare()
        {
            var target = AccessTools.Method(typeof(CollectionDeck), "GetPreferredPremiumThatCanBeAdded",
                new[] { typeof(string), typeof(int).MakeByRefType() });
            var helper = AccessTools.Method(typeof(CollectionDeck), "CanAnyVariantBeAddedAsOwned",
                new[] { typeof(string), typeof(TAG_PREMIUM), typeof(int).MakeByRefType() });
            if (target == null || helper == null || target.GetParameters()[1].Name != "variantId")
            {
                Plugin.Log.LogWarning("CollectionDeck premium-selection methods changed in this client build; " +
                    "PreferNormalCopies disabled (deckbuilder uses game default). An update to the mod is needed.");
                return false;
            }
            canAnyVariant = (CanAnyVariantFn)System.Delegate.CreateDelegate(typeof(CanAnyVariantFn), null, helper);
            return true;
        }

        [HarmonyPrefix]
        public static bool Prefix(CollectionDeck __instance, string cardId, ref int variantId, ref TAG_PREMIUM? __result)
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
                    if (canAnyVariant(__instance, cardId, premium, out int ownedVariant))
                    {
                        variantId = ownedVariant;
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
