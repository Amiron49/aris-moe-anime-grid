using System.Text;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class TagHelpTests
{
    [Test]
    public async Task EmbeddedDictionary_Loads()
    {
        await Assert.That(TagHelp.EnsureLoaded()).IsGreaterThan(300);
    }

    [Test]
    [Arguments("youkai")]
    [Arguments("yokai")]
    [Arguments("iyashikei")]
    [Arguments("isekai")]
    [Arguments("mecha")]
    [Arguments("josei")]
    [Arguments("seinen")]
    [Arguments("shoujo-ai")]
    [Arguments("tsundere")]
    [Arguments("harem")]
    public async Task CommonAndObscureTags_HaveExplanations(string tag)
    {
        await Assert.That(TagHelp.Find(tag)).IsNotNull();
    }

    [Test]
    public async Task Find_IgnoresCaseHyphensAndSpaces()
    {
        var expected = TagHelp.Find("shoujo ai");
        await Assert.That(expected).IsNotNull();
        await Assert.That(TagHelp.Find("Shoujo-Ai")).IsEqualTo(expected);
        await Assert.That(TagHelp.Find("  SHOUJO_ai ")).IsEqualTo(expected);
        await Assert.That(TagHelp.Find("shoujo - ai")).IsEqualTo(expected);
        await Assert.That(TagHelp.Find("coming-of-age")).IsEqualTo(TagHelp.Find("coming of age"));
    }

    [Test]
    public async Task Normalize_CollapsesSeparators()
    {
        await Assert.That(TagHelp.Normalize(" Fighting--Shounen ")).IsEqualTo("fighting shounen");
        await Assert.That(TagHelp.Normalize("swords & co")).IsEqualTo("swords & co");
    }

    [Test]
    public async Task Find_ReturnsNullForUnknownTags()
    {
        await Assert.That(TagHelp.Find("definitely not a real tag")).IsNull();
    }

    [Test]
    public async Task Parse_RejectsKeysThatNormalizeToTheSameTag()
    {
        using var json = new MemoryStream(Encoding.UTF8.GetBytes("""{"shoujo ai": "a", "Shoujo-Ai": "b"}"""));
        await Assert.That(() => TagHelp.Parse(json)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Parse_RejectsEmptyExplanations()
    {
        using var json = new MemoryStream(Encoding.UTF8.GetBytes("""{"isekai": " "}"""));
        await Assert.That(() => TagHelp.Parse(json)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Explanations_AreShortSentences()
    {
        foreach (var (tag, explanation) in TagHelp.All)
        {
            await Assert.That(explanation.Length).IsLessThanOrEqualTo(160).Because(tag);
            await Assert.That(explanation).EndsWith(".").Because(tag);
        }
    }

    [Test]
    public async Task TagDescribe_UsesExplanation_AndFallsBackForUnknownTags()
    {
        await Assert.That(new Tag("Youkai").Describe()).IsEqualTo(TagHelp.Find("youkai"));
        await Assert.That(new Tag("Some Obscure Tag").Describe()).IsEqualTo("Tagged 'some obscure tag' on anime databases.");
    }
}
