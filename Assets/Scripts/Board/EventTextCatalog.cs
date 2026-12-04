using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Match;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 可持久化的事件文本配置资产（存放在 Resources/EventText/EventTextCatalog）。
    /// 保存每个事件的自定义标题、描述及各选项的标题与描述；留空字段自动回退到内核默认文本。
    /// </summary>
    public sealed class EventTextCatalog : ScriptableObject
    {
        public const string ResourcesPath = "EventText/EventTextCatalog";
        public const string AssetPath = "Assets/Resources/EventText/EventTextCatalog.asset";

        [Serializable]
        public sealed class EventOptionTextEntry
        {
            public string label;
            public string description;
        }

        [Serializable]
        public sealed class EventTextEntry
        {
            public string eventId;
            public string title;
            public string description;
            public List<EventOptionTextEntry> options = new List<EventOptionTextEntry>();
        }

        [SerializeField] private List<EventTextEntry> events = new List<EventTextEntry>();

        private Dictionary<string, EventTextEntry> lookup;

        public IList<EventTextEntry> Events => events;

        private void OnEnable()
        {
            RebuildLookup();
        }

        public void RebuildLookup()
        {
            lookup = new Dictionary<string, EventTextEntry>(StringComparer.Ordinal);
            if (events == null)
            {
                return;
            }

            for (int i = 0; i < events.Count; i++)
            {
                EventTextEntry entry = events[i];
                if (entry != null && !string.IsNullOrEmpty(entry.eventId) && !lookup.ContainsKey(entry.eventId))
                {
                    lookup[entry.eventId] = entry;
                }
            }
        }

        public bool TryGetEntry(string eventId, out EventTextEntry entry)
        {
            if (string.IsNullOrEmpty(eventId))
            {
                entry = null;
                return false;
            }

            if (lookup == null)
            {
                RebuildLookup();
            }

            return lookup.TryGetValue(eventId, out entry);
        }

        public EventTextEntry GetOrCreateEntry(MatchEventDefinition definition)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (!TryGetEntry(definition.Id, out EventTextEntry entry))
            {
                entry = new EventTextEntry
                {
                    eventId = definition.Id,
                    title = string.Empty,
                    description = string.Empty
                };
                events.Add(entry);
                RebuildLookup();
            }

            if (entry.options == null)
            {
                entry.options = new List<EventOptionTextEntry>();
            }

            while (entry.options.Count < definition.Options.Count)
            {
                entry.options.Add(new EventOptionTextEntry());
            }

            return entry;
        }

        public void EnsureDefaultsForCatalog()
        {
            IReadOnlyList<MatchEventDefinition> all = MatchEventCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                GetOrCreateEntry(all[i]);
            }
        }

        public Dictionary<string, MatchEventTextOverride> BuildOverrideDictionary()
        {
            Dictionary<string, MatchEventTextOverride> map =
                new Dictionary<string, MatchEventTextOverride>(StringComparer.Ordinal);
            if (events == null)
            {
                return map;
            }

            for (int i = 0; i < events.Count; i++)
            {
                EventTextEntry entry = events[i];
                if (entry == null || string.IsNullOrEmpty(entry.eventId))
                {
                    continue;
                }

                List<MatchEventOptionTextOverride> optionOverrides = new List<MatchEventOptionTextOverride>();
                if (entry.options != null)
                {
                    for (int j = 0; j < entry.options.Count; j++)
                    {
                        EventOptionTextEntry opt = entry.options[j];
                        optionOverrides.Add(new MatchEventOptionTextOverride
                        {
                            Label = opt != null ? opt.label : string.Empty,
                            Description = opt != null ? opt.description : string.Empty
                        });
                    }
                }

                map[entry.eventId] = new MatchEventTextOverride
                {
                    Title = entry.title,
                    Description = entry.description,
                    Options = optionOverrides
                };
            }

            return map;
        }
    }
}
