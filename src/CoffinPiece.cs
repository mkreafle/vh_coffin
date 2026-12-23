using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>
    /// Builds the coffin prefab from the vanilla wood chest, so networking, storage, wards,
    /// damage and sounds are the game's own, and adds it to the Hammer.
    /// </summary>
    internal static class CoffinPiece
    {
        // Permanent: worlds store built coffins by a hash of this name.
        internal const string PrefabName = "piece_coffinchest";
        internal static readonly int PrefabHash = PrefabName.GetStableHashCode();

        private const string DisplayName = "Coffin";

        private static GameObject _holder;
        private static GameObject _prefab;
        private static Sprite _icon;

        internal static bool Is(Piece piece) => piece != null && Utils.GetPrefabName(piece.gameObject) == PrefabName;

        /// <summary>
        /// Runs every time a world loads. The prefab is rebuilt each time because the vanilla
        /// assets it points at belong to that load.
        /// </summary>
        internal static void Register(ZNetScene scene)
        {
            try
            {
                GameObject chest = Find(scene, "piece_chest_wood");
                GameObject floor = Find(scene, "wood_floor");
                PieceTable hammer = Find(scene, "Hammer").GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces;

                if (_prefab != null) UnityEngine.Object.Destroy(_prefab);
                _prefab = Build(scene, chest, WoodMaterial(floor));

                scene.m_prefabs.Add(_prefab);

                // The piece table outlives a world, so drop the entry from the previous load.
                hammer.m_pieces.RemoveAll(p => p == null || p.name == PrefabName);
                int after = hammer.m_pieces.FindIndex(p => p.name == chest.name);
                hammer.m_pieces.Insert(after + 1, _prefab);

                Plugin.Log.LogInfo($"Registered {PrefabName}.");
            }
            catch (Exception e)
            {
                // Never let this escape: it would abort ZNetScene.Awake and break the world load.
                Plugin.Log.LogError($"Could not register {PrefabName}; coffins are unavailable. {e}");
            }
        }

        private static GameObject Build(ZNetScene scene, GameObject chest, Material wood)
        {
            if (_holder == null)
            {
                // Children of an inactive object never run Awake, so the prefab stays inert.
                _holder = new GameObject("CoffinChest_Prefabs");
                _holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(_holder);
            }

            GameObject coffin = UnityEngine.Object.Instantiate(chest, _holder.transform, false);
            coffin.name = PrefabName;
            coffin.transform.localPosition = Vector3.zero;
            coffin.transform.localRotation = Quaternion.identity;

            WearNTear wear = coffin.GetComponent<WearNTear>();
            Container container = coffin.GetComponent<Container>();
            Piece piece = coffin.GetComponent<Piece>();

            // Replace the chest's model and colliders; keep only its snow cover.
            Transform snow = wear.m_snow != null ? wear.m_snow.transform : null;
            foreach (Transform child in coffin.transform.Cast<Transform>().ToList())
            {
                if (child != snow) UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
            if (snow != null)
            {
                snow.localPosition = new Vector3(0f, CoffinMesh.LidTop - 0.06f, 0f);
                snow.localScale = new Vector3(0.75f, 0.35f, 0.27f);
            }

            GameObject visual = Child(coffin.transform, "New");
            Model(visual.transform, "body", CoffinMesh.Body(), wood);
            GameObject closed = Model(visual.transform, "lid_closed", CoffinMesh.Lid(), wood);
            closed.transform.localPosition = CoffinMesh.ClosedLidPosition;
            GameObject open = Model(visual.transform, "lid_open", CoffinMesh.Lid(), wood);
            open.transform.localPosition = CoffinMesh.OpenLidPosition;
            open.transform.localRotation = CoffinMesh.OpenLidRotation;
            open.SetActive(false);

            MeshCollider collider = Child(coffin.transform, "collider").AddComponent<MeshCollider>();
            collider.convex = true;
            collider.sharedMesh = CoffinMesh.Hull();

            wear.m_new = wear.m_worn = wear.m_broken = visual;
            wear.m_fragmentRoots = new GameObject[0];

            container.m_name = DisplayName;
            // Only the builder can open it, and it cannot be removed with the Hammer until empty.
            container.m_privacy = Container.PrivacySetting.Private;
            container.m_width = Coffin.Columns;
            container.m_height = Coffin.MinRows;
            container.m_open = open;
            container.m_closed = closed;

            piece.m_name = DisplayName;
            piece.m_description = "When you die, your belongings come here. You can only have one.";
            piece.m_icon = Icon() ?? piece.m_icon;
            piece.m_resources = new[]
            {
                Cost(scene, "Wood", 10),
                Cost(scene, "GreydwarfEye", 1),
            };
            coffin.AddComponent<Coffin>();
            return coffin;
        }

        private static GameObject Find(ZNetScene scene, string name)
        {
            return scene.m_prefabs.FirstOrDefault(p => p != null && p.name == name)
                ?? throw new InvalidOperationException($"Vanilla prefab '{name}' not found.");
        }

        private static Material WoodMaterial(GameObject floor)
        {
            return floor.GetComponent<WearNTear>().m_new.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
        }

        private static Piece.Requirement Cost(ZNetScene scene, string item, int amount)
        {
            return new Piece.Requirement
            {
                m_resItem = Find(scene, item).GetComponent<ItemDrop>(),
                m_amount = amount,
                m_recover = true,
            };
        }

        private static GameObject Child(Transform parent, string name)
        {
            GameObject child = new GameObject(name) { layer = parent.gameObject.layer };
            child.transform.SetParent(parent, false);
            return child;
        }

        private static GameObject Model(Transform parent, string name, Mesh mesh, Material material)
        {
            GameObject model = Child(parent, name);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = material;
            return model;
        }

        private static Sprite Icon()
        {
            if (_icon != null) return _icon;
            // By reflection: this class also has ReadOnlySpan overloads, a type net472 lacks, so
            // a direct call does not compile.
            MethodInfo loadImage = AccessTools.Method("UnityEngine.ImageConversion:LoadImage",
                new[] { typeof(Texture2D), typeof(byte[]) });
            using (Stream stream = typeof(CoffinPiece).Assembly.GetManifestResourceStream("CoffinChest.icon.png"))
            using (MemoryStream bytes = new MemoryStream())
            {
                if (stream == null || loadImage == null) return null;
                stream.CopyTo(bytes);
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!(bool)loadImage.Invoke(null, new object[] { texture, bytes.ToArray() })) return null;
                _icon = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                return _icon;
            }
        }
    }
}
