using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Cards;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 可持久化的卡牌表现配置资产（存放在 Resources/CardPresentation/CardPresentationCatalog）。
    /// 集中保存每张卡牌的自定义名称、卡面立绘、色调、暗角遮罩、边框色，以及多词条（Tag）叠加覆层。
    /// </summary>
    public sealed class CardPresentationCatalog : ScriptableObject
    {
        public const string ResourcesPath = "CardPresentation/CardPresentationCatalog";
        public const string AssetPath = "Assets/Resources/CardPresentation/CardPresentationCatalog.asset";
        public const float DefaultScrimAlpha = 0.58f;

        [Serializable]
        public sealed class CardPresentationEntry
        {
            public string cardId;
            public string displayName;
            public string upgradedDisplayName;
            public Sprite artSprite;
            public Sprite upgradedArtSprite;
            public Color artTint = Color.white;
            public bool preserveAspect;
            public bool overrideScrimAlpha;
            [Range(0f, 1f)]
            public float scrimAlpha = DefaultScrimAlpha;
            public bool overrideFrameColor;
            public Color frameColor = new Color(0.93f, 0.71f, 0.28f, 1f);
            public string intro;
            public string artNote;
        }

        [Serializable]
        public sealed class TagOverlayEntry
        {
            public CardTag tag;
            public bool enabled = true;
            public Sprite overlaySprite;
            public Color tint = Color.white;
        }

        public static readonly CardTag[] OrderedTags =
        {
            CardTag.Weapon,
            CardTag.Tool,
            CardTag.Waste,
            CardTag.Food,
            CardTag.Companion,
            CardTag.Trap,
            CardTag.Estate,
            CardTag.Craft,
            CardTag.Resource,
            CardTag.Mascot,
            CardTag.Disease,
            CardTag.Event,
            CardTag.Vehicle,
            CardTag.Apparel
        };

        [SerializeField] private List<CardPresentationEntry> cards = new List<CardPresentationEntry>();
        [SerializeField] private List<TagOverlayEntry> tagOverlays = new List<TagOverlayEntry>();

        private Dictionary<string, CardPresentationEntry> entryLookup;
        private Dictionary<CardTag, TagOverlayEntry> tagLookup;

        public IList<CardPresentationEntry> Cards => cards;
        public IList<TagOverlayEntry> TagOverlays => tagOverlays;

        private void OnEnable()
        {
            RebuildLookups();
        }

        public void RebuildLookups()
        {
            entryLookup = new Dictionary<string, CardPresentationEntry>(StringComparer.Ordinal);
            if (cards != null)
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    CardPresentationEntry entry = cards[i];
                    if (entry != null && !string.IsNullOrEmpty(entry.cardId) && !entryLookup.ContainsKey(entry.cardId))
                    {
                        entryLookup[entry.cardId] = entry;
                    }
                }
            }

            tagLookup = new Dictionary<CardTag, TagOverlayEntry>();
            if (tagOverlays != null)
            {
                for (int i = 0; i < tagOverlays.Count; i++)
                {
                    TagOverlayEntry overlay = tagOverlays[i];
                    if (overlay != null && overlay.tag != CardTag.None && !tagLookup.ContainsKey(overlay.tag))
                    {
                        tagLookup[overlay.tag] = overlay;
                    }
                }
            }
        }

        public bool TryGetEntry(string baseId, out CardPresentationEntry entry)
        {
            if (string.IsNullOrEmpty(baseId))
            {
                entry = null;
                return false;
            }

            if (entryLookup == null)
            {
                RebuildLookups();
            }

            return entryLookup.TryGetValue(baseId, out entry);
        }

        public CardPresentationEntry GetOrCreateEntry(string baseId)
        {
            if (string.IsNullOrEmpty(baseId))
            {
                throw new ArgumentException("Card baseId is required.", nameof(baseId));
            }

            if (TryGetEntry(baseId, out CardPresentationEntry existing))
            {
                return existing;
            }

            CardPresentationEntry created = new CardPresentationEntry
            {
                cardId = baseId,
                artTint = Color.white,
                scrimAlpha = DefaultScrimAlpha,
                frameColor = new Color(0.93f, 0.71f, 0.28f, 1f)
            };
            cards.Add(created);
            RebuildLookups();
            return created;
        }

        public bool TryGetTagOverlay(CardTag tag, out TagOverlayEntry overlay)
        {
            if (tag == CardTag.None)
            {
                overlay = null;
                return false;
            }

            if (tagLookup == null)
            {
                RebuildLookups();
            }

            return tagLookup.TryGetValue(tag, out overlay);
        }

        public TagOverlayEntry GetOrCreateTagOverlay(CardTag tag)
        {
            if (TryGetTagOverlay(tag, out TagOverlayEntry existing))
            {
                return existing;
            }

            TagOverlayEntry created = new TagOverlayEntry
            {
                tag = tag,
                enabled = true,
                tint = Color.white
            };
            tagOverlays.Add(created);
            RebuildLookups();
            return created;
        }

        public void EnsureDefaultsForDatabase(CardDatabase database)
        {
            if (database == null)
            {
                return;
            }

            bool added = false;
            IReadOnlyList<CardDefinition> all = database.All;
            for (int i = 0; i < all.Count; i++)
            {
                CardDefinition card = all[i];
                if (!TryGetEntry(card.Id, out _))
                {
                    cards.Add(new CardPresentationEntry
                    {
                        cardId = card.Id,
                        artTint = Color.white,
                        scrimAlpha = DefaultScrimAlpha,
                        frameColor = new Color(0.93f, 0.71f, 0.28f, 1f)
                    });
                    added = true;
                }
            }

            for (int i = 0; i < OrderedTags.Length; i++)
            {
                CardTag tag = OrderedTags[i];
                if (!TryGetTagOverlay(tag, out _))
                {
                    tagOverlays.Add(new TagOverlayEntry
                    {
                        tag = tag,
                        enabled = true,
                        tint = Color.white
                    });
                    added = true;
                }
            }

            if (added)
            {
                RebuildLookups();
            }
        }

        public Dictionary<string, string> BuildNameOverrideDictionary()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (cards == null)
            {
                return map;
            }

            for (int i = 0; i < cards.Count; i++)
            {
                CardPresentationEntry entry = cards[i];
                if (entry == null || string.IsNullOrEmpty(entry.cardId))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(entry.displayName))
                {
                    map[entry.cardId] = entry.displayName.Trim();
                }

                if (!string.IsNullOrWhiteSpace(entry.upgradedDisplayName))
                {
                    map[entry.cardId + "+"] = entry.upgradedDisplayName.Trim();
                }
            }

            return map;
        }

        public string ResolveIntro(CardDefinition card)
        {
            if (card == null)
            {
                return string.Empty;
            }

            if (TryGetEntry(card.BaseId, out CardPresentationEntry entry) &&
                entry != null &&
                !string.IsNullOrWhiteSpace(entry.intro))
            {
                return entry.intro.Trim();
            }

            return CardDesignText.Intro(card);
        }
    }
}
