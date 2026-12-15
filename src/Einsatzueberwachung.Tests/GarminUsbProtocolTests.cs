using Einsatzueberwachung.LiveTracking;

namespace Einsatzueberwachung.Tests;

public class GarminUsbProtocolTests
{
    [Fact]
    public void TryParseProductData_ReadsIdVersionAndFirstDescription()
    {
        byte[] payload =
        [
            0x34, 0x12, 0x37, 0x01,
            (byte)'G', (byte)'a', (byte)'r', (byte)'m', (byte)'i', (byte)'n', (byte)' ', (byte)'G', (byte)'P', (byte)'S', 0,
            (byte)'i', (byte)'g', (byte)'n', (byte)'o', (byte)'r', (byte)'e', (byte)'d'
        ];

        Assert.True(GarminUsbProtocol.TryParseProductData(payload, out GarminProductData? product));
        Assert.NotNull(product);
        Assert.Equal((ushort)0x1234, product.ProductId);
        Assert.Equal((ushort)311, product.SoftwareVersion);
        Assert.Equal("Garmin GPS", product.Description);
    }

    [Fact]
    public void TryParseProtocolArray_DecodesCapabilityRecordsAndPvtSupport()
    {
        byte[] payload =
        [
            (byte)'A', 10, 0,
            (byte)'A', 0x20, 0x03,
            (byte)'D', 0x20, 0x03
        ];

        Assert.True(GarminUsbProtocol.TryParseProtocolArray(payload, out IReadOnlyList<GarminProtocolIdentifier> protocols));
        Assert.Equal(new[] { "A010", "A800", "D800" }, protocols.Select(protocol => protocol.ToString()));
        Assert.True(GarminUsbProtocol.SupportsPvt(protocols));
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 3, 4 })]
    [InlineData(new byte[] { 0, 0, 0 })]
    public void TryParseProtocolArray_RejectsMalformedOrUnknownRecords(byte[] payload)
    {
        Assert.False(GarminUsbProtocol.TryParseProtocolArray(payload, out _));
    }

    [Fact]
    public void SupportsPvt_RequiresCommandProtocolAndPvtDataTypes()
    {
        GarminProtocolIdentifier[] protocols =
        [
            new('A', 10),
            new('A', 800)
        ];

        Assert.False(GarminUsbProtocol.SupportsPvt(protocols));
    }
}
