using UnityEngine;

namespace HangarGame.Core
{
    public struct MechProfile
    {
        public int id;
        public string name;
        public Color themeColor;
        public float maxHp;
        public float attackPower;
        public float moveSpeed;
        public float holoScaleMult;
        public float bayScale;
        public string bayMaterialPath;
        public string bayObjectName;
    }

    public static class HangarDefinitions
    {
        public const string HangarFullPrefab = "Assets/Prefabs/Base/HANGARFULL.prefab";
        public const string MechPrefab = "Assets/Prefabs/Mech01/Mech01.prefab";
        public const string HoloMaterial = "Assets/Prefabs/Holo.mat";
        public const string MechFallbackMaterial = "Assets/Prefabs/Mech01/Mech01.mat";

        public const string BrokenHeadPrefab = "Assets/Prefabs/Mech01/BrokenParts/HeadBroken.fbx";
        public const string BrokenLeftArmPrefab = "Assets/Prefabs/Mech01/BrokenParts/LeftArmBroken.fbx";
        public const string BrokenRightArmPrefab = "Assets/Prefabs/Mech01/BrokenParts/RightArmBroken.fbx";

        public const string JaegerPrefab = "Assets/Prefabs/Eger/Eger.prefab";
        public const string JaegerPlatePrefab = "Assets/Prefabs/Eger/Plate.fbx";
        public const string SpearPrefab = "Assets/Prefabs/Eger/EgerSpear.fbx";
        public const string ShieldPrefab = "Assets/Prefabs/Eger/EgerShield.fbx";

        public static readonly string[] JaegerStagePrefabs =
        {
            "Assets/Prefabs/Eger/EgerHead.fbx",
            "Assets/Prefabs/Eger/EgerLeftArm.fbx",
            "Assets/Prefabs/Eger/EgerRightArm.fbx",
            "Assets/Prefabs/Eger/EgerShield.fbx",
            "Assets/Prefabs/Eger/EgerSpear.fbx"
        };

        public static readonly MechProfile[] MechProfiles =
        {
            new MechProfile
            {
                id = 0,
                name = "Страж-1 (Лёгкий)",
                themeColor = new Color(0.15f, 0.75f, 0.85f),
                maxHp = 100f,
                attackPower = 21f,
                moveSpeed = 100f,
                holoScaleMult = 0.92f,
                bayScale = 20f,
                bayMaterialPath = "Assets/Prefabs/Mech01/Mech01_Guard_Cyan.mat",
                bayObjectName = "Bay_Mech_0_Страж-1"
            },
            new MechProfile
            {
                id = 1,
                name = "Атлант-2 (Штурм)",
                themeColor = new Color(0.2f, 0.45f, 0.85f),
                maxHp = 140f,
                attackPower = 29f,
                moveSpeed = 68f,
                holoScaleMult = 1.0f,
                bayScale = 21.2f,
                bayMaterialPath = "Assets/Prefabs/Mech01/Mech01_Atlant_Blue.mat",
                bayObjectName = "Bay_Mech_1_Атлант-2"
            },
            new MechProfile
            {
                id = 2,
                name = "Голиаф-3 (Тяжёлый)",
                themeColor = new Color(0.85f, 0.5f, 0.15f),
                maxHp = 200f,
                attackPower = 38f,
                moveSpeed = 46f,
                holoScaleMult = 1.12f,
                bayScale = 22.8f,
                bayMaterialPath = "Assets/Prefabs/Mech01/Mech01_Goliath_Orange.mat",
                bayObjectName = "Bay_Mech_2_Голиаф-3"
            }
        };
    }
}
