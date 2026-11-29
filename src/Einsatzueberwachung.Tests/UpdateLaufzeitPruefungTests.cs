using Einsatzueberwachung.Domain.Services;
using Xunit;

namespace Einsatzueberwachung.Tests;

public sealed class UpdateLaufzeitPruefungTests : IDisposable
{
    private readonly string _wurzel = Path.Combine(Path.GetTempPath(), "laufzeit-" + Guid.NewGuid().ToString("N"));
    private string Paket => Path.Combine(_wurzel, "paket");
    private string Shared => Path.Combine(_wurzel, "shared");

    public UpdateLaufzeitPruefungTests()
    {
        Directory.CreateDirectory(Path.Combine(Paket, "server"));
        Installiert("Microsoft.NETCore.App", "9.0.15");
        Installiert("Microsoft.AspNetCore.App", "9.0.15");
    }

    public void Dispose()
    {
        try { Directory.Delete(_wurzel, true); } catch (IOException) { }
    }

    private void Installiert(string name, string version) => Directory.CreateDirectory(Path.Combine(Shared, name, version));

    private void Braucht(string version) => File.WriteAllText(Path.Combine(Paket, "server", "Einsatzueberwachung.Server.runtimeconfig.json"), $$"""
        { "runtimeOptions": { "tfm": "net{{version[..2].TrimEnd('.')}}", "frameworks": [
            { "name": "Microsoft.NETCore.App", "version": "{{version}}" },
            { "name": "Microsoft.AspNetCore.App", "version": "{{version}}" } ] } }
        """);

    [Fact]
    public void GleicheHauptversion_Ok() { Braucht("9.0.0"); Assert.Null(UpdateLaufzeitPruefung.FehlendeLaufzeit(Paket, Shared)); }

    [Fact]
    public void NeueHauptversion_Fehlt_MitPaketnamen()
    {
        Braucht("10.0.0");
        var text = UpdateLaufzeitPruefung.FehlendeLaufzeit(Paket, Shared);
        Assert.NotNull(text);
        Assert.Contains("aspnetcore-runtime-10.0", text);
        Assert.Contains("nichts geändert", text);
    }

    [Fact]
    public void NeueHauptversion_Installiert_Ok()
    {
        Installiert("Microsoft.NETCore.App", "10.0.1");
        Installiert("Microsoft.AspNetCore.App", "10.0.1-rtm");
        Braucht("10.0.0");
        Assert.Null(UpdateLaufzeitPruefung.FehlendeLaufzeit(Paket, Shared));
    }

    [Fact]
    public void OhneRuntimeConfig_KeinEinwand() => Assert.Null(UpdateLaufzeitPruefung.FehlendeLaufzeit(Paket, Shared));
}
