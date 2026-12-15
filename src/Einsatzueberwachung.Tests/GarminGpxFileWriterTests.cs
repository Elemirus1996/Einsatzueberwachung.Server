using Einsatzueberwachung.LiveTracking;

namespace Einsatzueberwachung.Tests;

public sealed class GarminGpxFileWriterTests : IDisposable
{
    private readonly string _volumePath = Path.Combine(
        Path.GetTempPath(),
        "eu-garmin-gpx-" + Guid.NewGuid().ToString("N"));

    public GarminGpxFileWriterTests() => Directory.CreateDirectory(_volumePath);

    [Fact]
    public void Write_CreatesGpxUnderSelectedGarminFolder()
    {
        string fileName = GarminGpxFileWriter.Write(Device(), "Suchgebiet.gpx", [1, 2, 3]);
        string targetPath = Path.Combine(_volumePath, "Garmin", "GPX", fileName);

        Assert.Equal("Suchgebiet.gpx", fileName);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(targetPath));
    }

    [Fact]
    public void Write_DoesNotOverwriteCollisions_AndIsIdempotentForSameContent()
    {
        string firstName = GarminGpxFileWriter.Write(Device(), "Route.gpx", [1, 2, 3]);
        string secondName = GarminGpxFileWriter.Write(Device(), "Route.gpx", [4, 5, 6]);
        string repeatedName = GarminGpxFileWriter.Write(Device(), "Route.gpx", [4, 5, 6]);
        string directory = Path.Combine(_volumePath, "Garmin", "GPX");

        Assert.Equal("Route.gpx", firstName);
        Assert.Equal("Route_1.gpx", secondName);
        Assert.Equal(secondName, repeatedName);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(directory, firstName)));
        Assert.Equal(new byte[] { 4, 5, 6 }, File.ReadAllBytes(Path.Combine(directory, secondName)));
    }

    [Theory]
    [InlineData("../outside.gpx")]
    [InlineData(@"..\outside.gpx")]
    [InlineData(@"D:\outside.gpx")]
    public void Write_RejectsPathsOutsideTheGarminGpxFolder(string fileName) =>
        Assert.Throws<ArgumentException>(() => GarminGpxFileWriter.Write(Device(), fileName, [1]));

    [Fact]
    public void Write_RejectsNonMassStorageDevices()
    {
        GarminDetectedDevice device = Device() with { ModeLabel = "MTP" };

        Assert.Throws<InvalidOperationException>(
            () => GarminGpxFileWriter.Write(device, "Route.gpx", [1]));
    }

    public void Dispose()
    {
        if (Directory.Exists(_volumePath))
            Directory.Delete(_volumePath, recursive: true);
    }

    private GarminDetectedDevice Device() =>
        new("container-id", "GPSMAP", "VID_091E&PID_1234", "Massenspeicher", "Flash", false)
        {
            ExplorerPath = _volumePath
        };
}
