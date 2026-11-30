using Einsatzueberwachung.Server.Components;

namespace Einsatzueberwachung.Tests;

public class MentionTextareaRenderTests
{
    [Fact]
    public void RenderWithMentions_EscapedDelimiters_AreRenderedAsPlainText()
    {
        var text = "Pruefung @[Hund:Rex \\| Alpha \\] 1|dog-1] erfolgreich";

        var html = MentionTextarea.RenderWithMentions(text).Value;

        Assert.Contains("Rex | Alpha ] 1", html, StringComparison.Ordinal);
        Assert.Contains("/stammdaten?tab=dogs&amp;highlight=dog-1", html, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderWithMentions_LegacyTypedToken_StillRenders()
    {
        var text = "Hinweis @[Team:Alpha]";

        var html = MentionTextarea.RenderWithMentions(text).Value;

        Assert.Contains("Alpha", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=", html, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderWithMentions_LegacyUntypedToken_StillRenders()
    {
        var text = "Hinweis @[Irgendein Name]";

        var html = MentionTextarea.RenderWithMentions(text).Value;

        Assert.Contains("Irgendein Name", html, StringComparison.Ordinal);
        Assert.Contains("mention-badge", html, StringComparison.Ordinal);
    }

    [Fact]
    public void GetTextareaCssClass_BorderlessOption_AppliesBareModifierAndPreservesAdditionalClass()
    {
        var standard = new MentionTextarea { AdditionalClass = "mb-2" };
        var borderless = new MentionTextarea { Borderless = true, AdditionalClass = "el-mention-input" };

        Assert.Equal("form-control mb-2", standard.GetTextareaCssClass());
        Assert.Equal("form-control mention-textarea-bare el-mention-input", borderless.GetTextareaCssClass());
    }

    [Fact]
    public async Task SubmitFromKeyboardAsync_SyncsValueAndInvokesSubmitOnlyForNonWhitespaceText()
    {
        string? syncedText = null;
        var submitCount = 0;
        var component = new MentionTextarea
        {
            Value = string.Empty,
            ValueChanged = Microsoft.AspNetCore.Components.EventCallback.Factory.Create<string>(this, value => syncedText = value),
            OnSubmit = Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => submitCount++)
        };

        await component.SubmitFromKeyboardAsync("   ");
        Assert.Equal("   ", syncedText);
        Assert.Equal(0, submitCount);

        await component.SubmitFromKeyboardAsync("Funkspruch eingegangen");
        Assert.Equal("Funkspruch eingegangen", syncedText);
        Assert.Equal(1, submitCount);
    }
}
