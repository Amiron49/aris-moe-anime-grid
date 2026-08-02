using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class GridDefinitionTests
{
    private readonly GridDefinition _grid = new(Guid.Empty,
        (new TestRestriction(0), new TestRestriction(0)),
        (new TestRestriction(1), new TestRestriction(1)),
        (new TestRestriction(2), new TestRestriction(2))
    );


    [Test]
    [Arguments(0, 0)]
    [Arguments(2, 0)]
    [Arguments(3, 1)]
    [Arguments(5, 1)]
    [Arguments(7, 2)]
    [Arguments(10, null)]
    public async Task GetByIndex_DifferentIndexes_GetsCorrectRow(uint index, int? expectedRow)
    {
        var pair = _grid.GetByIndex(index);

        if (expectedRow == null)
        {
            await Assert.That(pair).IsNull();
            return;
        }

        await Assert.That(pair).IsNotNull();
        await Assert.That(pair!.Value.Row.RestrictionDefinition.Name).IsEqualTo(expectedRow.ToString());
    }

    [Test]
    [Arguments(0, 0)]
    [Arguments(2, 2)]
    [Arguments(3, 0)]
    [Arguments(5, 2)]
    [Arguments(7, 1)]
    [Arguments(10, null)]
    public async Task GetByIndex_DifferentIndexes_GetsCorrectColumn(uint index, int? expectedColumn)
    {
        var pair = _grid.GetByIndex(index);

        if (expectedColumn == null)
        {
            await Assert.That(pair).IsNull();
            return;
        }

        await Assert.That(pair).IsNotNull();
        await Assert.That(pair!.Value.Column.RestrictionDefinition.Name).IsEqualTo(expectedColumn.ToString());
    }
    

    private class TestRestriction(int position) : IAnimeRestriction, IAnimeRestrictionDefinition
    {
        public IAnimeRestrictionDefinition RestrictionDefinition => this;
        public static IAnimeRestrictionDefinition Instance => TestRestrictionDefinition.Instance;
        public string Name => position.ToString();
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;

        public bool Matches(AnimeInfo animeInfo)
        {
            throw new NotImplementedException();
        }

        public string Explain() => "Test";

        private class TestRestrictionDefinition : IAnimeRestrictionDefinition
        {
            // ReSharper disable once MemberHidesStaticFromOuterClass
            public static IAnimeRestrictionDefinition Instance { get; } = new TestRestrictionDefinition();
            public string Name => "Test";
            public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        }
    }
}