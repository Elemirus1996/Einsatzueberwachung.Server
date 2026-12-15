using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Einsatzueberwachung.LiveTracking;

public sealed record GarminDetectedDevice(
    string DeviceKey,
    string DisplayName,
    string HardwareId,
    string ModeLabel,
    string Components,
    bool IsActive)
{
    public string? ExplorerPath { get; init; }

    public bool HasExplorerPath => !string.IsNullOrWhiteSpace(ExplorerPath);

    public override string ToString() => DisplayName;
}

internal sealed record GarminPnpDeviceNode(
    string InstanceId,
    string? ContainerId,
    string? FriendlyName,
    string? Description,
    string? Manufacturer,
    string? DeviceClass,
    string? Service,
    IReadOnlyList<string> HardwareIds);

internal static class GarminDeviceDiscovery
{
    private static readonly Regex HardwareIdPattern = new(@"VID_[0-9A-F]{4}&PID_[0-9A-F]{4}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<GarminDetectedDevice> Discover(
        string? activeInstanceId,
        string? activeDisplayName,
        string? activeHardwareId)
    {
        IReadOnlyList<GarminDetectedDevice> devices = GroupGarminNodes(
            ReadPresentGarminNodes(),
            activeInstanceId,
            activeDisplayName,
            activeHardwareId);
        IReadOnlyDictionary<string, string> volumePaths = ReadVolumePathsByContainer();

        var devicesWithVolumePaths = devices.Select(device =>
        {
            if (device.ModeLabel.Contains("Massenspeicher", StringComparison.OrdinalIgnoreCase) &&
                volumePaths.TryGetValue(device.DeviceKey, out string? explorerPath))
                return device with { ExplorerPath = explorerPath };

            return device;
        }).ToArray();

        GarminDetectedDevice[] massStorageDevices = devicesWithVolumePaths
            .Where(device => device.ModeLabel.Contains("Massenspeicher", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (massStorageDevices.Length == 1 && string.IsNullOrWhiteSpace(massStorageDevices[0].ExplorerPath))
        {
            string? fallbackPath = FindUniqueGarminDriveRoot();
            if (!string.IsNullOrWhiteSpace(fallbackPath))
            {
                string deviceKey = massStorageDevices[0].DeviceKey;
                return devicesWithVolumePaths
                    .Select(device => device.DeviceKey == deviceKey ? device with { ExplorerPath = fallbackPath } : device)
                    .ToArray();
            }
        }

        return devicesWithVolumePaths;
    }

    internal static IReadOnlyList<GarminDetectedDevice> GroupGarminNodes(
        IEnumerable<GarminPnpDeviceNode> deviceNodes,
        string? activeInstanceId,
        string? activeDisplayName = null,
        string? activeHardwareId = null,
        IReadOnlyDictionary<string, string>? volumePathsByContainer = null)
    {
        var groups = deviceNodes
            .Where(IsGarminNode)
            // Container IDs keep a handheld's USB, storage and portable-device nodes together.
            .GroupBy(node => node.ContainerId ?? $"instance:{node.InstanceId}", StringComparer.OrdinalIgnoreCase);

        var detectedDevices = new List<GarminDetectedDevice>();
        bool activeDeviceFound = false;

        foreach (var group in groups)
        {
            GarminPnpDeviceNode[] nodes = group.ToArray();
            bool isActive = !string.IsNullOrWhiteSpace(activeInstanceId) &&
                nodes.Any(node => string.Equals(node.InstanceId, activeInstanceId, StringComparison.OrdinalIgnoreCase));
            bool hasUsbGpsInterface = isActive || nodes.Any(node =>
                string.Equals(node.DeviceClass, "GARMIN Devices", StringComparison.OrdinalIgnoreCase));
            bool hasMassStorage = nodes.Any(IsMassStorageNode);
            bool hasMtp = nodes.Any(IsMtpNode);

            var modes = new List<string>();
            if (hasUsbGpsInterface)
                modes.Add("USB-GPS");
            if (hasMassStorage)
                modes.Add("Massenspeicher");
            else if (hasMtp)
                modes.Add("MTP");
            if (modes.Count == 0)
                modes.Add("Garmin-Gerät");

            string displayName = isActive && !string.IsNullOrWhiteSpace(activeDisplayName)
                ? activeDisplayName
                : hasMassStorage && !hasUsbGpsInterface
                    ? "Garmin-Handgerät"
                    : SelectDisplayName(nodes);
            string hardwareId = isActive && !string.IsNullOrWhiteSpace(activeHardwareId)
                ? activeHardwareId
                : FindHardwareId(nodes);
            string components = GetComponentSummary(nodes, hasMassStorage, hasMtp);
            string? explorerPath = hasMassStorage &&
                volumePathsByContainer != null &&
                volumePathsByContainer.TryGetValue(group.Key, out string? mountPath)
                    ? mountPath
                    : null;

            detectedDevices.Add(new GarminDetectedDevice(
                group.Key,
                displayName,
                hardwareId,
                string.Join(" · ", modes),
                components,
                isActive)
            {
                ExplorerPath = explorerPath
            });
            activeDeviceFound |= isActive;
        }

        if (!activeDeviceFound && !string.IsNullOrWhiteSpace(activeInstanceId))
        {
            detectedDevices.Add(new GarminDetectedDevice(
                $"active:{activeInstanceId}",
                string.IsNullOrWhiteSpace(activeDisplayName) ? "Garmin USB GPS" : activeDisplayName,
                activeHardwareId ?? string.Empty,
                "USB-GPS",
                string.Empty,
                true));
        }

        return detectedDevices
            .OrderByDescending(device => device.IsActive)
            .ThenBy(device => device.ModeLabel, StringComparer.OrdinalIgnoreCase)
            .ThenBy(device => device.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IReadOnlyDictionary<string, string> ReadVolumePathsByContainer()
    {
        var volumePaths = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        Guid interfaceGuid = NativeMethods.GUID_DEVINTERFACE_VOLUME;
        IntPtr deviceInfoSet = NativeMethods.SetupDiGetClassDevs(
            ref interfaceGuid,
            IntPtr.Zero,
            IntPtr.Zero,
            NativeMethods.DIGCF_PRESENT | NativeMethods.DIGCF_DEVICEINTERFACE);
        if (deviceInfoSet == NativeMethods.INVALID_HANDLE_VALUE)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SetupDiGetClassDevs could not enumerate volume interfaces.");

        try
        {
            for (uint index = 0; ; index++)
            {
                var interfaceData = new NativeMethods.SP_DEVICE_INTERFACE_DATA
                {
                    cbSize = (uint)Marshal.SizeOf<NativeMethods.SP_DEVICE_INTERFACE_DATA>()
                };
                if (!NativeMethods.SetupDiEnumDeviceInterfaces(deviceInfoSet, IntPtr.Zero, ref interfaceGuid, index, ref interfaceData))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == NativeMethods.ERROR_NO_MORE_ITEMS)
                        break;

                    throw new Win32Exception(error, "SetupDiEnumDeviceInterfaces could not enumerate volume interfaces.");
                }

                NativeMethods.SetupDiGetDeviceInterfaceDetail(deviceInfoSet, ref interfaceData, IntPtr.Zero, 0, out uint requiredSize, IntPtr.Zero);
                if (requiredSize == 0)
                    continue;

                IntPtr detailBuffer = Marshal.AllocHGlobal(checked((int)requiredSize));
                IntPtr deviceInfoBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.SP_DEVINFO_DATA>());
                try
                {
                    Marshal.WriteInt32(detailBuffer, 0, IntPtr.Size == 8 ? 8 : 6);
                    var deviceInfoData = new NativeMethods.SP_DEVINFO_DATA
                    {
                        cbSize = (uint)Marshal.SizeOf<NativeMethods.SP_DEVINFO_DATA>()
                    };
                    Marshal.StructureToPtr(deviceInfoData, deviceInfoBuffer, false);
                    if (!NativeMethods.SetupDiGetDeviceInterfaceDetail(deviceInfoSet, ref interfaceData, detailBuffer, requiredSize, out _, deviceInfoBuffer))
                        continue;

                    string? volumeName = Marshal.PtrToStringUni(IntPtr.Add(detailBuffer, sizeof(uint)));
                    if (string.IsNullOrWhiteSpace(volumeName))
                        continue;

                    deviceInfoData = Marshal.PtrToStructure<NativeMethods.SP_DEVINFO_DATA>(deviceInfoBuffer);
                    string? containerId = ReadContainerId(deviceInfoSet, ref deviceInfoData);
                    if (string.IsNullOrWhiteSpace(containerId))
                        continue;

                    if (!volumePaths.TryGetValue(containerId, out List<string>? mountPaths))
                    {
                        mountPaths = new List<string>();
                        volumePaths.Add(containerId, mountPaths);
                    }

                    mountPaths.AddRange(ReadVolumeMountPoints(volumeName));
                }
                finally
                {
                    Marshal.FreeHGlobal(deviceInfoBuffer);
                    Marshal.FreeHGlobal(detailBuffer);
                }
            }
        }
        finally
        {
            NativeMethods.SetupDiDestroyDeviceInfoList(deviceInfoSet);
        }

        return volumePaths.ToDictionary(
            entry => entry.Key,
            entry => SelectExplorerPath(entry.Value),
            StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<string> ReadVolumeMountPoints(string volumeName)
    {
        char[] buffer = new char[1024];
        if (!NativeMethods.GetVolumePathNamesForVolumeName(volumeName, buffer, (uint)buffer.Length, out uint requiredSize))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != NativeMethods.ERROR_MORE_DATA || requiredSize == 0 || requiredSize > 32768)
                return Array.Empty<string>();

            buffer = new char[checked((int)requiredSize)];
            if (!NativeMethods.GetVolumePathNamesForVolumeName(volumeName, buffer, (uint)buffer.Length, out _))
                return Array.Empty<string>();
        }

        return new string(buffer)
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(path => path.Length >= 3 && path[1] == ':' && path[2] == '\\')
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string SelectExplorerPath(IEnumerable<string> paths)
    {
        string[] candidates = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return candidates.FirstOrDefault(HasGarminVolumeLabel) ??
            candidates.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).FirstOrDefault() ??
            string.Empty;
    }

    private static string? FindUniqueGarminDriveRoot()
    {
        var roots = new List<string>();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable)
                continue;

            try
            {
                if (drive.IsReady && string.Equals(drive.VolumeLabel, "GARMIN", StringComparison.OrdinalIgnoreCase))
                    roots.Add(drive.RootDirectory.FullName);
            }
            catch (IOException ex)
            {
                Trace.TraceWarning($"Could not inspect Garmin volume {drive.Name}: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning($"Could not inspect Garmin volume {drive.Name}: {ex.Message}");
            }
        }

        string[] uniqueRoots = roots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return uniqueRoots.Length == 1 ? uniqueRoots[0] : null;
    }

    private static bool HasGarminVolumeLabel(string path)
    {
        try
        {
            var drive = new DriveInfo(path);
            return drive.IsReady && string.Equals(drive.VolumeLabel, "GARMIN", StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static List<GarminPnpDeviceNode> ReadPresentGarminNodes()
    {
        var devices = new List<GarminPnpDeviceNode>();
        IntPtr deviceInfoSet = NativeMethods.SetupDiGetClassDevs(
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            NativeMethods.DIGCF_PRESENT | NativeMethods.DIGCF_ALLCLASSES);
        if (deviceInfoSet == NativeMethods.INVALID_HANDLE_VALUE)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SetupDiGetClassDevs could not enumerate present devices.");

        try
        {
            for (uint index = 0; ; index++)
            {
                var deviceInfoData = new NativeMethods.SP_DEVINFO_DATA
                {
                    cbSize = (uint)Marshal.SizeOf<NativeMethods.SP_DEVINFO_DATA>()
                };
                if (!NativeMethods.SetupDiEnumDeviceInfo(deviceInfoSet, index, ref deviceInfoData))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == NativeMethods.ERROR_NO_MORE_ITEMS)
                        break;

                    throw new Win32Exception(error, "SetupDiEnumDeviceInfo could not enumerate present devices.");
                }

                string? instanceId = ReadDeviceInstanceId(deviceInfoSet, ref deviceInfoData);
                if (string.IsNullOrWhiteSpace(instanceId))
                    continue;

                string? friendlyName = ReadDeviceProperty(deviceInfoSet, ref deviceInfoData, NativeMethods.SPDRP_FRIENDLYNAME);
                string? description = ReadDeviceProperty(deviceInfoSet, ref deviceInfoData, NativeMethods.SPDRP_DEVICEDESC);
                string? manufacturer = ReadDeviceProperty(deviceInfoSet, ref deviceInfoData, NativeMethods.SPDRP_MFG);
                string? deviceClass = ReadDeviceProperty(deviceInfoSet, ref deviceInfoData, NativeMethods.SPDRP_CLASS);
                string? service = ReadDeviceProperty(deviceInfoSet, ref deviceInfoData, NativeMethods.SPDRP_SERVICE);
                IReadOnlyList<string> hardwareIds = ReadHardwareIds(deviceInfoSet, ref deviceInfoData);

                var node = new GarminPnpDeviceNode(
                    instanceId,
                    null,
                    friendlyName,
                    description,
                    manufacturer,
                    deviceClass,
                    service,
                    hardwareIds);
                if (IsGarminNode(node))
                {
                    node = node with { ContainerId = ReadContainerId(deviceInfoSet, ref deviceInfoData) };
                    devices.Add(node);
                }
            }
        }
        finally
        {
            NativeMethods.SetupDiDestroyDeviceInfoList(deviceInfoSet);
        }

        return devices;
    }

    private static string? ReadDeviceInstanceId(IntPtr deviceInfoSet, ref NativeMethods.SP_DEVINFO_DATA deviceInfoData)
    {
        var instanceId = new StringBuilder(1024);
        return NativeMethods.SetupDiGetDeviceInstanceId(deviceInfoSet, ref deviceInfoData, instanceId, (uint)instanceId.Capacity, out _)
            ? instanceId.ToString()
            : null;
    }

    private static string? ReadDeviceProperty(IntPtr deviceInfoSet, ref NativeMethods.SP_DEVINFO_DATA deviceInfoData, uint property)
    {
        byte[] buffer = new byte[4096];
        if (!NativeMethods.SetupDiGetDeviceRegistryProperty(deviceInfoSet, ref deviceInfoData, property, out uint dataType, buffer, (uint)buffer.Length, out uint requiredSize) ||
            (dataType != NativeMethods.REG_SZ && dataType != NativeMethods.REG_EXPAND_SZ))
            return null;

        int byteLength = (int)Math.Min(requiredSize, (uint)buffer.Length);
        return Encoding.Unicode.GetString(buffer, 0, byteLength).TrimEnd('\0');
    }

    private static IReadOnlyList<string> ReadHardwareIds(IntPtr deviceInfoSet, ref NativeMethods.SP_DEVINFO_DATA deviceInfoData)
    {
        byte[] buffer = new byte[4096];
        if (!NativeMethods.SetupDiGetDeviceRegistryProperty(deviceInfoSet, ref deviceInfoData, NativeMethods.SPDRP_HARDWAREID, out uint dataType, buffer, (uint)buffer.Length, out uint requiredSize) ||
            dataType != NativeMethods.REG_MULTI_SZ)
            return Array.Empty<string>();

        int byteLength = (int)Math.Min(requiredSize, (uint)buffer.Length);
        return Encoding.Unicode.GetString(buffer, 0, byteLength)
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string? ReadContainerId(IntPtr deviceInfoSet, ref NativeMethods.SP_DEVINFO_DATA deviceInfoData)
    {
        byte[] buffer = new byte[16];
        NativeMethods.DEVPROPKEY propertyKey = NativeMethods.PKEY_DEVICE_CONTAINER_ID;
        if (!NativeMethods.SetupDiGetDeviceProperty(deviceInfoSet, ref deviceInfoData, ref propertyKey, out uint propertyType, buffer, (uint)buffer.Length, out uint requiredSize, 0) ||
            propertyType != NativeMethods.DEVPROP_TYPE_GUID ||
            requiredSize < (uint)buffer.Length)
            return null;

        return new Guid(buffer).ToString("D");
    }

    private static bool IsGarminNode(GarminPnpDeviceNode node) =>
        ContainsGarmin(node.InstanceId) ||
        ContainsGarmin(node.FriendlyName) ||
        ContainsGarmin(node.Description) ||
        ContainsGarmin(node.Manufacturer) ||
        node.HardwareIds.Any(ContainsGarmin);

    private static bool ContainsGarmin(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        (value.Contains("VID_091E", StringComparison.OrdinalIgnoreCase) ||
         value.Contains("GARMIN", StringComparison.OrdinalIgnoreCase));

    private static bool IsMassStorageNode(GarminPnpDeviceNode node) =>
        string.Equals(node.DeviceClass, "DiskDrive", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(node.Service, "USBSTOR", StringComparison.OrdinalIgnoreCase) ||
        node.InstanceId.StartsWith("USBSTOR\\", StringComparison.OrdinalIgnoreCase);

    private static bool IsMtpNode(GarminPnpDeviceNode node) =>
        string.Equals(node.DeviceClass, "WPD", StringComparison.OrdinalIgnoreCase) ||
        node.InstanceId.StartsWith("SWD\\WPDBUSENUM", StringComparison.OrdinalIgnoreCase);

    private static string SelectDisplayName(IEnumerable<GarminPnpDeviceNode> nodes)
    {
        GarminPnpDeviceNode? namedNode = nodes.FirstOrDefault(node =>
            !string.IsNullOrWhiteSpace(node.FriendlyName) &&
            !string.Equals(node.FriendlyName, "USB-Massenspeichergerät", StringComparison.OrdinalIgnoreCase));

        return namedNode?.FriendlyName ??
            nodes.Select(node => node.Description).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ??
            "Garmin-Gerät";
    }

    private static string FindHardwareId(IEnumerable<GarminPnpDeviceNode> nodes)
    {
        foreach (GarminPnpDeviceNode node in nodes)
        {
            Match match = HardwareIdPattern.Match(node.InstanceId);
            if (!match.Success)
                match = HardwareIdPattern.Match(string.Join(" ", node.HardwareIds));
            if (match.Success)
                return match.Value.ToUpperInvariant();
        }

        return string.Empty;
    }

    private static string GetComponentSummary(IEnumerable<GarminPnpDeviceNode> nodes, bool hasMassStorage, bool hasMtp)
    {
        IEnumerable<string?> names = hasMassStorage
            ? nodes.Where(node => string.Equals(node.DeviceClass, "DiskDrive", StringComparison.OrdinalIgnoreCase))
                .Select(node => node.FriendlyName ?? node.Description)
            : hasMtp
                ? nodes.Where(IsMtpNode).Select(node => node.FriendlyName ?? node.Description)
                : Array.Empty<string?>();

        return string.Join(" · ", names
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(NormalizeComponentName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
    }

    private static string NormalizeComponentName(string? name)
    {
        string normalized = name?.Trim() ?? string.Empty;
        return normalized.StartsWith("Garmin Garmin ", StringComparison.OrdinalIgnoreCase)
            ? normalized["Garmin ".Length..]
            : normalized;
    }
}
