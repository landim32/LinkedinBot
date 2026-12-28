using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.AppServices;

namespace LinkedinBot.Tests.Infra.AppServices;

public class ApplyButtonClassifierTest
{
    private static ApplyKind Classify(params (string? Text, string? AriaLabel)[] actions) =>
        ApplyButtonClassifier.Classify(actions.Select(a => new ApplyActionCandidate(a.Text, a.AriaLabel)));

    [Theory]
    [InlineData("Candidatura simplificada", "", ApplyKind.EasyApply)]
    [InlineData("", "Usar a candidatura simplificada para a vaga Dev na empresa ACME", ApplyKind.EasyApply)]
    [InlineData("Candidatar-se", "Candidatura simplificada", ApplyKind.EasyApply)]
    [InlineData("  CANDIDATURA\n  simplificada ", null, ApplyKind.EasyApply)]
    [InlineData("Candidatar-se", "", ApplyKind.External)]
    [InlineData(null, "Candidatar-se à vaga Dev no site da empresa", ApplyKind.External)]
    [InlineData("candidatar-se", null, ApplyKind.External)]
    [InlineData("Salvar", "Salvar vaga", ApplyKind.None)]
    [InlineData("", "", ApplyKind.None)]
    public void Classify_ShouldReadTheButtonText(string? text, string? ariaLabel, ApplyKind expected) =>
        Assert.Equal(expected, Classify((text, ariaLabel)));

    [Fact]
    public void Classify_ShouldIgnoreTheBadgeOfASimilarJobCard()
    {
        // A card starts with the job title and only mentions the badge further on.
        var kind = Classify(("Dev Java\nACME · Candidatura simplificada", null), ("Candidatar-se", null));

        Assert.Equal(ApplyKind.External, kind);
    }

    [Fact]
    public void Classify_ShouldPreferEasyApply_WhenAnyApplyButtonSaysSo()
    {
        var kind = Classify(("Candidatar-se", null), ("Candidatura simplificada", null));

        Assert.Equal(ApplyKind.EasyApply, kind);
    }

    [Theory]
    [InlineData("Continuar", null, true, ApplyKind.EasyApply)]
    [InlineData(null, "Continuar candidatura à vaga Dev", true, ApplyKind.EasyApply)]
    [InlineData("Continuar", null, false, ApplyKind.None)]
    [InlineData("Ver mais", null, true, ApplyKind.None)]
    public void Classify_ShouldReadASavedDraft_OnlyOnTheApplyButton(string? text, string? ariaLabel, bool hasApplyClass, ApplyKind expected) =>
        Assert.Equal(expected, ApplyButtonClassifier.Classify([new ApplyActionCandidate(text, ariaLabel, hasApplyClass)]));

    [Fact]
    public void Classify_ShouldBeNone_WithoutAnyAction() => Assert.Equal(ApplyKind.None, Classify());
}
