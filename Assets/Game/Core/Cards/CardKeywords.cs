using System;
using System.Collections.Generic;
using System.Text;

namespace ProjectArtOfAll.Core.Cards
{
    /// <summary>
    /// 卡面关键词与配色。放在纯内核里，是为了让「哪句话里的哪个词该上什么色」只有一份定义，
    /// 并且能被 <c>Game.Core.Checks</c> 断言——UI 层只负责把富文本贴到 Text 上。
    /// </summary>
    public static class CardKeywords
    {
        public const string DamageColor = "#E8705F";
        public const string ShieldColor = "#E7C05C";
        public const string PoisonColor = "#83CF6B";
        public const string BurnColor = "#EF9152";
        public const string HealColor = "#8FDC9F";
        public const string RegenerationColor = "#6FE3B4";
        public const string CooldownColor = "#6EC6E6";
        public const string SlowColor = "#7EA7EC";
        public const string MultiplyColor = "#BE8CEB";
        public const string DiceColor = "#7FCBBA";
        public const string MutedColor = "#9C9A92";
        public const string MascotColor = "#E9B85C";
        public const string DiseaseColor = "#A5C86B";

        private static readonly Dictionary<string, string> Colors =
            new Dictionary<string, string>
            {
                { "生命再生", HealColor },
                { "最大生命", HealColor },
                { "再生", RegenerationColor },
                { "冷却时间", CooldownColor },
                { "多重释放", MultiplyColor },
                { "额外施放", MultiplyColor },
                { "骰值", DiceColor },
                { "骰数", DiceColor },
                { "修正", DiceColor },
                { "剧毒", PoisonColor },
                { "中毒", PoisonColor },
                { "灼烧", BurnColor },
                { "燃烧", BurnColor },
                { "护盾获得", ShieldColor },
                { "护盾", ShieldColor },
                { "格挡", ShieldColor },
                { "治疗", HealColor },
                { "充能", CooldownColor },
                { "加速", CooldownColor },
                { "缓速", SlowColor },
                { "删除", MutedColor },
                { "摧毁", MutedColor },
                { "销毁", MutedColor },
                { "价值", ShieldColor },
                { "藏品", MascotColor },
                { "载具", DiceColor },
                { "疾病", DiseaseColor },
                { "吸血", HealColor },
                { "召回", HealColor },
                { "修复", HealColor },
                { "伤害", DamageColor }
            };

        /// <summary>匹配顺序：长词优先，免得「生命再生」被「再生」抢先吃掉。</summary>
        private static readonly string[] Keywords = BuildKeywords();

        public static IReadOnlyList<string> All => Keywords;

        public static bool IsKeyword(string keyword)
        {
            return keyword != null && Colors.ContainsKey(keyword);
        }

        public static string ColorOf(string keyword)
        {
            string color;
            return keyword != null && Colors.TryGetValue(keyword, out color) ? color : null;
        }

        /// <summary>把一段卡面文案里的关键词包上颜色与粗体；单次扫描，不会把已插入的标签再替换一遍。</summary>
        public static string Colorize(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(text.Length + 32);
            int index = 0;
            int plainModifierIndex = -1;
            while (index < text.Length)
            {
                if (TryMatchSignedNumberBeforeModifier(text, index, out int numberLen, out int modifierIdx))
                {
                    AppendColored(builder, DiceColor, text.Substring(index, numberLen));
                    plainModifierIndex = modifierIdx;
                    index += numberLen;
                    continue;
                }

                if (TryMatchDiceExpression(text, index, out string diceDisplay, out int diceLen))
                {
                    AppendColored(builder, DiceColor, diceDisplay);
                    index += diceLen;
                    continue;
                }

                string matched = MatchAt(text, index);
                if (matched != null)
                {
                    if (string.Equals(matched, "修正", StringComparison.Ordinal))
                    {
                        if (index == plainModifierIndex)
                        {
                            builder.Append(matched);
                            index += matched.Length;
                            continue;
                        }

                        if (TryMatchSignedNumberAfterModifier(text, index + matched.Length, out int spaceLen, out int afterNumLen))
                        {
                            builder.Append(matched);
                            if (spaceLen > 0)
                            {
                                builder.Append(text, index + matched.Length, spaceLen);
                            }

                            AppendColored(builder, DiceColor, text.Substring(index + matched.Length + spaceLen, afterNumLen));
                            index += matched.Length + spaceLen + afterNumLen;
                            continue;
                        }
                    }

                    AppendColored(builder, Colors[matched], matched);
                    index += matched.Length;
                    continue;
                }

                builder.Append(text[index]);
                index++;
            }

            return builder.ToString();
        }

        private static void AppendColored(StringBuilder builder, string color, string token)
        {
            builder.Append("<color=")
                .Append(color)
                .Append("><b>")
                .Append(token)
                .Append("</b></color>");
        }

        private static bool TryMatchSignedNumberBeforeModifier(
            string text,
            int index,
            out int numberLength,
            out int modifierIndex)
        {
            numberLength = 0;
            modifierIndex = -1;
            if (!TryReadSignedNumber(text, index, out numberLength))
            {
                return false;
            }

            int scan = index + numberLength;
            int limit = Math.Min(text.Length, scan + 8);
            while (scan < limit)
            {
                if (scan + 2 <= text.Length &&
                    text[scan] == '修' &&
                    text[scan + 1] == '正')
                {
                    modifierIndex = scan;
                    return true;
                }

                char ch = text[scan];
                if (ch == '，' || ch == '。' || ch == '；' || ch == ',' || ch == '.' || ch == '\n')
                {
                    return false;
                }

                scan++;
            }

            return false;
        }

        private static bool TryMatchSignedNumberAfterModifier(
            string text,
            int afterModifierIndex,
            out int spaceLength,
            out int numberLength)
        {
            spaceLength = 0;
            numberLength = 0;
            int scan = afterModifierIndex;
            while (scan < text.Length && text[scan] == ' ')
            {
                scan++;
                spaceLength++;
            }

            return TryReadSignedNumber(text, scan, out numberLength);
        }

        private static bool TryReadSignedNumber(string text, int index, out int length)
        {
            length = 0;
            if (index < 0 || index + 1 >= text.Length)
            {
                return false;
            }

            char sign = text[index];
            if (sign != '+' && sign != '-')
            {
                return false;
            }

            int scan = index + 1;
            while (scan < text.Length && text[scan] >= '0' && text[scan] <= '9')
            {
                scan++;
            }

            if (scan == index + 1)
            {
                return false;
            }

            length = scan - index;
            return true;
        }

        private static bool TryMatchDiceExpression(
            string text,
            int index,
            out string normalizedDisplay,
            out int length)
        {
            normalizedDisplay = null;
            length = 0;
            if (index < 0 || index >= text.Length)
            {
                return false;
            }

            if (index > 0)
            {
                char prev = text[index - 1];
                if ((prev >= 'a' && prev <= 'z') ||
                    (prev >= 'A' && prev <= 'Z') ||
                    (prev >= '0' && prev <= '9'))
                {
                    return false;
                }
            }

            int scan = index;
            char first = text[scan];
            if (first == 'X' || first == 'x')
            {
                scan++;
            }
            else if (first >= '0' && first <= '9')
            {
                while (scan < text.Length && text[scan] >= '0' && text[scan] <= '9')
                {
                    scan++;
                }
            }

            if (scan >= text.Length || (text[scan] != 'd' && text[scan] != 'D'))
            {
                return false;
            }

            int dPos = scan;
            scan++;
            int faceStart = scan;
            while (scan < text.Length && text[scan] >= '0' && text[scan] <= '9')
            {
                scan++;
            }

            if (scan == faceStart)
            {
                return false;
            }

            length = scan - index;
            char[] chars = text.Substring(index, length).ToCharArray();
            chars[dPos - index] = 'D';
            normalizedDisplay = new string(chars);
            return true;
        }

        public static bool ContainsKeyword(string text, string keyword)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(keyword))
            {
                return false;
            }

            for (int index = 0; index < text.Length; index++)
            {
                if (TryMatchSignedNumberBeforeModifier(text, index, out int numberLen, out _) ||
                    TryMatchDiceExpression(text, index, out _, out numberLen))
                {
                    index += numberLen - 1;
                    continue;
                }

                string matched = MatchAt(text, index);
                if (matched != null)
                {
                    if (string.Equals(matched, keyword, StringComparison.Ordinal))
                    {
                        return true;
                    }

                    index += matched.Length - 1;
                }
            }

            return false;
        }

        public static string MatchAt(string text, int index)
        {
            if (string.IsNullOrEmpty(text) || index < 0 || index >= text.Length)
            {
                return null;
            }

            for (int order = 0; order < Keywords.Length; order++)
            {
                string keyword = Keywords[order];
                if (string.CompareOrdinal(text, index, keyword, 0, keyword.Length) == 0 &&
                    IsValidKeywordMatch(text, index, keyword))
                {
                    return keyword;
                }
            }

            return null;
        }

        private static bool IsValidKeywordMatch(string text, int index, string keyword)
        {
            if (string.Equals(keyword, "再生", StringComparison.Ordinal))
            {
                // 排除「不再生效」「不再生成」等「不再 + 生...」的非状态词误匹配。
                if (index > 0 && text[index - 1] == '不')
                {
                    return false;
                }
            }

            return true;
        }

        private static string[] BuildKeywords()
        {
            List<string> keys = new List<string>(Colors.Keys);
            keys.Sort((left, right) => right.Length != left.Length
                ? right.Length.CompareTo(left.Length)
                : string.CompareOrdinal(left, right));
            return keys.ToArray();
        }
    }
}
