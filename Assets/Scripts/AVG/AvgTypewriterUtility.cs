using System.Collections.Generic;
using System.Text;

namespace ProjectArtOfAll.AVG
{
    /// <summary>
    /// 逐字文本工具：在统计可见字符与截取前缀时安全跳过富文本标签（如 &lt;color=...&gt;），
    /// 避免打字过程中半截标签裸露在屏幕上。
    /// </summary>
    public static class AvgTypewriterUtility
    {
        public static int CountVisibleCharacters(string source)
        {
            if (string.IsNullOrEmpty(source))
            {
                return 0;
            }

            int count = 0;
            int index = 0;
            while (index < source.Length)
            {
                if (source[index] == '<')
                {
                    int closeIndex = source.IndexOf('>', index);
                    if (closeIndex >= 0)
                    {
                        index = closeIndex + 1;
                        continue;
                    }
                }

                count++;
                index++;
            }

            return count;
        }

        public static string SliceVisibleCharacters(string source, int visibleCount)
        {
            if (string.IsNullOrEmpty(source) || visibleCount <= 0)
            {
                return string.Empty;
            }

            int totalVisible = CountVisibleCharacters(source);
            if (visibleCount >= totalVisible)
            {
                return source;
            }

            StringBuilder builder = new StringBuilder(source.Length);
            Stack<string> openTags = new Stack<string>();
            int shown = 0;
            int index = 0;

            while (index < source.Length && shown < visibleCount)
            {
                if (source[index] == '<')
                {
                    int closeIndex = source.IndexOf('>', index);
                    if (closeIndex >= 0)
                    {
                        string tag = source.Substring(index, closeIndex - index + 1);
                        builder.Append(tag);
                        TrackTag(tag, openTags);
                        index = closeIndex + 1;
                        continue;
                    }
                }

                builder.Append(source[index]);
                shown++;
                index++;
            }

            while (openTags.Count > 0)
            {
                builder.Append("</").Append(openTags.Pop()).Append('>');
            }

            return builder.ToString();
        }

        private static void TrackTag(string tag, Stack<string> openTags)
        {
            if (tag.Length < 3)
            {
                return;
            }

            if (tag[1] == '/')
            {
                if (openTags.Count > 0)
                {
                    openTags.Pop();
                }

                return;
            }

            if (tag[tag.Length - 2] == '/')
            {
                return;
            }

            int end = tag.IndexOfAny(new[] { '=', ' ', '>' }, 1);
            if (end > 1)
            {
                openTags.Push(tag.Substring(1, end - 1));
            }
        }
    }
}
