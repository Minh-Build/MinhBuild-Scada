using Scada.Core.Plc;

namespace Scada.Core.Tags;

public sealed record ReadItem(TagState Tag, int Offset);

/// <summary>Một lần đọc liên tục từ PLC, chứa nhiều tag.</summary>
public sealed class ReadBlock
{
    public PlcAddress Start { get; init; }
    public int Count { get; set; }
    public bool IsBit { get; init; }
    public List<ReadItem> Items { get; } = [];
}

/// <summary>
/// Gom các tag có địa chỉ gần nhau thành ít lần đọc nhất có thể,
/// giúp chu kỳ quét nhanh và giảm tải cho PLC.
/// </summary>
public static class TagReadPlanner
{
    public static List<ReadBlock> Plan(
        IEnumerable<TagState> tags,
        int maxWords = 480, int maxBits = 1024,
        int maxGapWords = 20, int maxGapBits = 64)
    {
        var blocks = new List<ReadBlock>();

        foreach (var group in tags.GroupBy(t => t.Address.Device))
        {
            bool isBit = new PlcAddress(group.Key, 0).IsBitDevice;
            int maxPoints = isBit ? maxBits : maxWords;
            int maxGap = isBit ? maxGapBits : maxGapWords;
            ReadBlock? current = null;

            foreach (var tag in group.OrderBy(t => t.Address.Number))
            {
                int length = isBit ? 1 : tag.Definition.DataType.WordLength();
                int start = tag.Address.Number;
                int end = start + length;

                if (current is not null)
                {
                    int currentEnd = current.Start.Number + current.Count;
                    if (start - currentEnd <= maxGap && end - current.Start.Number <= maxPoints)
                    {
                        current.Count = Math.Max(current.Count, end - current.Start.Number);
                        current.Items.Add(new ReadItem(tag, start - current.Start.Number));
                        continue;
                    }
                }

                current = new ReadBlock { Start = tag.Address, Count = length, IsBit = isBit };
                current.Items.Add(new ReadItem(tag, 0));
                blocks.Add(current);
            }
        }

        return blocks;
    }
}
