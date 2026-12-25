using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace CoffinChest
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        // Permanent: names the config file and identifies the mod to BepInEx.
        public const string PluginGuid = "mkreafle.coffinchest";
        public const string PluginName = "CoffinChest";
        public const string PluginVersion = "0.10.0";

        internal static ManualLogSource Log;
        internal static Plugin Instance;
        internal static ConfigEntry<KeyCode> StoreKey;
        internal static ConfigEntry<float> StoreRange;
        internal static ConfigEntry<bool> StoreHotbar;
        internal static ConfigEntry<KeyCode> RestockKey;
        internal static ConfigEntry<bool> UseChests;
        internal static ConfigEntry<float> UseRange;
        internal static ConfigEntry<bool> UseFuel;
        internal static ConfigEntry<bool> FeedAnimals;
        internal static ConfigEntry<float> FeedRange;

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            StoreKey = Config.Bind("Store nearby", "Key", KeyCode.BackQuote,
                "Key that stores your items in nearby chests. BackQuote is the ` ~ key. None turns it off.");
            StoreRange = Config.Bind("Store nearby", "Range", ChestAccess.MaxRange, new ConfigDescription(
                "How far away a chest can be, in metres.", new AcceptableValueRange<float>(1f, ChestAccess.MaxRange)));
            StoreHotbar = Config.Bind("Store nearby", "IncludeHotbar", false,
                "Also store items from the first inventory row.");
            RestockKey = Config.Bind("Restock", "Key", KeyCode.H,
                "Key that fills the slots you marked for restocking from nearby chests. None turns it off. Uses the Store nearby range.");
            UseChests = Config.Bind("Craft from chests", "Enabled", true,
                "Craft, upgrade and build with materials from nearby chests.");
            UseFuel = Config.Bind("Craft from chests", "Fuel", true,
                "Also take fuel for fires, smelters, ovens and shield generators from nearby chests. Needs Enabled.");
            UseRange = Config.Bind("Craft from chests", "Range", ChestAccess.MaxRange, new ConfigDescription(
                "How far away a chest can be, in metres.", new AcceptableValueRange<float>(1f, ChestAccess.MaxRange)));
            FeedAnimals = Config.Bind("Animal feeding", "Enabled", true,
                "Let hungry tamed animals eat from chests marked for it in the chest's Rules window.");
            FeedRange = Config.Bind("Animal feeding", "Range", ChestAccess.MaxRange, new ConfigDescription(
                "How far an animal can be from the chest, in metres.", new AcceptableValueRange<float>(1f, ChestAccess.MaxRange)));
            new Harmony(PluginGuid).PatchAll();
            Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
        }

        private void Update()
        {
            CoffinServer.Update();
            CoffinClient.Update();
            InventoryUi.Update();
            ChestMaterials.Update();
        }
    }

    // Awake is private, so it is named by string. A Prefix, because Awake itself indexes
    // m_prefabs: anything added before it runs is registered exactly like a vanilla prefab.
    // It runs once per world load, after ZRoutedRpc exists.
    [HarmonyPatch(typeof(ZNetScene), "Awake")]
    internal static class ZNetScene_Awake_Patch
    {
        private static void Prefix(ZNetScene __instance)
        {
            CoffinPiece.Register(__instance);
            CoffinServer.Start();
            CoffinClient.Start();
            ChestAccess.Start();
            ItemCategories.Start();
            ChestStacker.Start();
            ChestMaterials.Start();
        }
    }

    // Called only by the player who died, once their items are in the new tombstone.
    [HarmonyPatch(typeof(TombStone), nameof(TombStone.Setup))]
    internal static class TombStone_Setup_Patch
    {
        private static void Postfix(TombStone __instance, long ownerUID)
        {
            CoffinClient.OnTombstoneCreated(__instance.GetComponent<ZNetView>(), ownerUID);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
    internal static class Player_TryPlacePiece_Patch
    {
        private static bool Prefix(Player __instance, Piece piece, ref bool __result, out int __state)
        {
            string refusal = CoffinPiece.Is(piece) ? CoffinClient.WhyCannotBuild() : null;
            refusal = refusal ?? ChestMaterials.WhyCannotPay(__instance, piece);
            // The game checks here whether the materials were made with cheats.
            __state = ChestMaterials.BeginSpending(__instance);
            if (refusal == null) return true;
            __instance.Message(MessageHud.MessageType.Center, refusal);
            __result = false;
            return false;
        }

        private static void Finalizer(int __state) => ChestMaterials.End(__state);
    }
}
