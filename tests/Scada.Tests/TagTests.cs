using Scada.Core.Devices;
using Scada.Core.Tags;

namespace Scada.Tests;

public class TagTests
{
    private static TagDefinition Def(TagDataType type, double scale = 1) =>
        new() { Name = "T", Range = RangeKind.ReadWord, DataType = type, Scale = scale };

    [Theory]
    [InlineData(TagDataType.Int16, 1.0, -123.0)]
    [InlineData(TagDataType.Int16, 0.01, 2.55)]
    [InlineData(TagDataType.Int32, 1.0, 100000.0)]
    [InlineData(TagDataType.Int32, 1.0, -70000.0)]
    [InlineData(TagDataType.Float, 1.0, 45.5)]
    public void Codec_RoundTrip(TagDataType type, double scale, double value)
    {
        var def = Def(type, scale);
        var words = TagCodec.Encode(def, value);
        Assert.Equal(type.WordLength(), words.Length);
        Assert.Equal(value, TagCodec.Decode(def, words), 4);
    }

    [Fact]
    public void Codec_Int16_Overflow_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TagCodec.Encode(Def(TagDataType.Int16), 40000));

    [Theory]
    [InlineData(TagDataType.Int16, 1.0, -1, 42.0, "42")]
    [InlineData(TagDataType.Int16, 0.01, -1, 2.5, "2.50")]
    [InlineData(TagDataType.Int16, 0.1, -1, 12.3, "12.3")]
    [InlineData(TagDataType.Float, 1.0, -1, 49.819, "49.8")]
    [InlineData(TagDataType.Float, 1.0, 3, 49.8191, "49.819")]
    [InlineData(TagDataType.Int32, 1.0, 2, 5.0, "5.00")]
    public void DisplayValue_Decimals(TagDataType type, double scale, int decimals, double value, string expected)
    {
        var def = Def(type, scale);
        def.Decimals = decimals;
        var state = new TagState(def, "W0") { Value = value, IsGood = true };
        Assert.Equal(expected, state.DisplayValue);
    }
}
