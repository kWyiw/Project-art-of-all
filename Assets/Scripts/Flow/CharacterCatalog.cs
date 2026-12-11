using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectArtOfAll.Flow
{
    /// <summary>可选择角色规格：集中映射棋子预制体、立绘、头像与主题色。</summary>
    public sealed class CharacterSpec
    {
        public CharacterSpec(
            string id,
            string displayName,
            string standeePrefabPath,
            string illustrationPath,
            string portraitPath,
            Color accentColor,
            Color glowColor,
            string footerTag,
            float faceNormX,
            string visualObjectName,
            string modelObjectName)
        {
            Id = id;
            DisplayName = displayName;
            StandeePrefabPath = standeePrefabPath;
            IllustrationPath = illustrationPath;
            PortraitPath = portraitPath;
            AccentColor = accentColor;
            GlowColor = glowColor;
            FooterTag = footerTag;
            FaceNormX = faceNormX;
            VisualObjectName = visualObjectName;
            ModelObjectName = modelObjectName;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public string StandeePrefabPath { get; }
        public string IllustrationPath { get; }
        public string PortraitPath { get; }
        public Color AccentColor { get; }
        public Color GlowColor { get; }
        public string FooterTag { get; }
        public float FaceNormX { get; }
        public string VisualObjectName { get; }
        public string ModelObjectName { get; }
    }

    /// <summary>静态角色目录，支撑联机/单机互斥选角与表现层查表。</summary>
    public static class CharacterCatalog
    {
        public const string RedHoodId = "red_hood";
        public const string AstronautYellowId = "astronaut_yellow";
        public const string AstronautPurpleId = "astronaut_purple";
        public const string StasisId = "stasis";
        public const string JackdwhId = "jackdwh";
        public const string AstronautGreenId = "astronaut_green";
        public const string Boss1IllustrationPath = "Bosses/boss1_illustration";
        public const string Boss1PortraitPath = "Bosses/boss1_portrait";

        private static readonly List<CharacterSpec> Characters = new List<CharacterSpec>
        {
            new CharacterSpec(
                RedHoodId,
                "小红帽",
                "Standees/RedHood/PF_RedHoodStandee",
                "Standees/RedHood/red_hood_illustration",
                "Standees/RedHood/red_hood_portrait",
                new Color(0.18f, 0.56f, 0.62f, 1f),
                new Color(0.30f, 0.82f, 0.90f, 1f),
                "IEx-A//Red",
                0.45f,
                "RedHoodStandee",
                "RedHoodStandee_Model"),
            new CharacterSpec(
                AstronautPurpleId,
                "宇航员 · 紫",
                "Standees/AstronautGirl/PF_AstronautGirlStandee_Purple",
                "Standees/AstronautGirl/astronaut_girl_illustration",
                "Standees/AstronautGirl/astronaut_girl_portrait",
                new Color(0.56f, 0.34f, 0.82f, 1f),
                new Color(0.68f, 0.42f, 1.0f, 1f),
                "IEx-A//Astro",
                0.50f,
                "AstronautGirlStandee_Purple",
                "AstronautGirlStandee_Purple_Model"),
            new CharacterSpec(
                StasisId,
                "观星者",
                "Standees/Stasis/PF_StasisStandee",
                "Standees/Stasis/stasis_illustration",
                "Standees/Stasis/stasis_portrait",
                new Color(0.92f, 0.74f, 0.14f, 1f),
                new Color(1.0f, 0.82f, 0.20f, 1f),
                "IEx-A//Stasis",
                0.50f,
                "StasisStandee",
                "StasisStandee_Model"),
            new CharacterSpec(
                JackdwhId,
                "㳖晞",
                "Standees/Jackdwh/PF_JackdwhStandee",
                "Standees/Jackdwh/jackdwh_illustration",
                "Standees/Jackdwh/jackdwh_portrait",
                new Color(0.32f, 0.62f, 0.86f, 1f),
                new Color(0.46f, 0.78f, 0.98f, 1f),
                "IEx-A//Jackdwh",
                0.50f,
                "JackdwhStandee",
                "JackdwhStandee_Model"),
            new CharacterSpec(
                AstronautGreenId,
                "宇航员 · 绿",
                "Standees/AstronautGirl/PF_AstronautGirlStandee_Green",
                "Standees/AstronautGirl/astronaut_girl_illustration",
                "Standees/AstronautGirl/astronaut_girl_portrait",
                new Color(0.22f, 0.70f, 0.40f, 1f),
                new Color(0.28f, 0.88f, 0.50f, 1f),
                "IEx-A//Astro",
                0.50f,
                "AstronautGirlStandee_Green",
                "AstronautGirlStandee_Green_Model")
        };

        private static readonly Dictionary<string, Sprite> CachedSprites =
            new Dictionary<string, Sprite>(StringComparer.Ordinal);

        public static IReadOnlyList<CharacterSpec> All => Characters;

        public static CharacterSpec Find(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int index = 0; index < Characters.Count; index++)
            {
                if (string.Equals(Characters[index].Id, id, StringComparison.Ordinal))
                {
                    return Characters[index];
                }
            }

            return null;
        }

        public static CharacterSpec Get(string id)
        {
            return Find(id) ?? Characters[0];
        }

        public static CharacterSpec DefaultForSeat(int seatIndex)
        {
            if (seatIndex < 0 || seatIndex >= Characters.Count)
            {
                return Characters[0];
            }

            return Characters[seatIndex];
        }

        public static Sprite LoadPortrait(string characterId)
        {
            CharacterSpec spec = Get(characterId);
            return LoadSpriteCached(spec.PortraitPath);
        }

        public static Sprite LoadIllustration(string characterId)
        {
            CharacterSpec spec = Get(characterId);
            return LoadSpriteCached(spec.IllustrationPath);
        }

        public static Sprite LoadSprite(string resourcePath)
        {
            return LoadSpriteCached(resourcePath);
        }

        private static Sprite LoadSpriteCached(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath))
            {
                return null;
            }

            if (CachedSprites.TryGetValue(resourcePath, out Sprite cached) && cached != null)
            {
                return cached;
            }

            Sprite sprite = Resources.Load<Sprite>(resourcePath);
            if (sprite == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(resourcePath);
                if (tex != null)
                {
                    sprite = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f);
                    sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                }
            }

            if (sprite != null)
            {
                CachedSprites[resourcePath] = sprite;
            }

            return sprite;
        }
    }
}
