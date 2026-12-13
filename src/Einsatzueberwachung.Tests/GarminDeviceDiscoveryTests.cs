using Einsatzueberwachung.LiveTracking;

namespace Einsatzueberwachung.Tests;

public class GarminDeviceDiscoveryTests
{
    [Fact]
    public void GroupGarminNodes_CollapsesMassStorageChildrenByContainer()
    {
        string container = "556de79e-26f0-53c2-a68c-ee12ff23f164";
        GarminPnpDeviceNode[] nodes =
        [
            Node(@"USB\VID_091E&PID_2E8D\DEVICE", container, "USB-Massenspeichergerät", "USB", "USBSTOR",
                @"USB\VID_091E&PID_2E8D"),
            Node(@"USBSTOR\DISK&VEN_GARMIN&PROD_FLASH\DEVICE", container, "Garmin Garmin Flash USB Device", "DiskDrive", "disk"),
            Node(@"USBSTOR\DISK&VEN_GARMIN&PROD_SD\DEVICE", container, "Garmin Garmin SD Card USB Device", "DiskDrive", "disk"),
            Node(@"SWD\WPDBUSENUM\GARMIN", container, "GARMIN", "WPD", "WUDFWpdMtp")
        ];

        IReadOnlyList<GarminDetectedDevice> devices = GarminDeviceDiscovery.GroupGarminNodes(
            nodes,
            null,
            volumePathsByContainer: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [container] = @"D:\"
            });

        GarminDetectedDevice device = Assert.Single(devices);
        Assert.Equal("Garmin-Handgerät", device.DisplayName);
        Assert.Equal("Massenspeicher", device.ModeLabel);
        Assert.Equal("VID_091E&PID_2E8D", device.HardwareId);
        Assert.Equal(@"D:\", device.ExplorerPath);
        Assert.True(device.HasExplorerPath);
        Assert.Contains("Garmin Flash USB Device", device.Components);
        Assert.Contains("Garmin SD Card USB Device", device.Components);
        Assert.DoesNotContain("USB-Massenspeichergerät", device.Components);
        Assert.False(device.IsActive);
    }

    [Fact]
    public void GroupGarminNodes_MarksOnlyTheSelectedGpsDeviceForLiveTracking()
    {
        string activeInstanceId = @"USB\VID_091E&PID_0003\GPS";
        GarminPnpDeviceNode[] nodes =
        [
            Node(activeInstanceId, "361b644f-d5e7-11f1-8d17-2cf05d05898f", "Garmin USB GPS", "GARMIN Devices", "grmnusb",
                @"USB\VID_091E&PID_0003"),
            Node(@"USB\VID_091E&PID_2E8D\DEVICE", "556de79e-26f0-53c2-a68c-ee12ff23f164", "USB-Massenspeichergerät", "USB", "USBSTOR",
                @"USB\VID_091E&PID_2E8D"),
            Node(@"USBSTOR\DISK&VEN_GARMIN&PROD_FLASH\DEVICE", "556de79e-26f0-53c2-a68c-ee12ff23f164", "Garmin Garmin Flash USB Device", "DiskDrive", "disk")
        ];

        IReadOnlyList<GarminDetectedDevice> devices = GarminDeviceDiscovery.GroupGarminNodes(
            nodes,
            activeInstanceId,
            "Garmin USB GPS",
            "VID_091E&PID_0003");

        Assert.Equal(2, devices.Count);
        GarminDetectedDevice active = Assert.Single(devices.Where(device => device.IsActive));
        Assert.Equal("USB-GPS", active.ModeLabel);
        Assert.Equal("Massenspeicher", Assert.Single(devices.Where(device => !device.IsActive)).ModeLabel);
    }

    private static GarminPnpDeviceNode Node(
        string instanceId,
        string? containerId,
        string? friendlyName,
        string deviceClass,
        string service,
        params string[] hardwareIds) =>
        new(instanceId, containerId, friendlyName, friendlyName, "Garmin", deviceClass, service, hardwareIds);
}
