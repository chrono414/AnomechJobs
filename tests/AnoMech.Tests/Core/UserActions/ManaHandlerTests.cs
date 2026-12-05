using AnoMech.Core.UserActions;

namespace AnoMech.Tests;

public class ManaHandlerTests
{
    [TestCase(JobId.Summoner, 3, 24, 2400)]
    [TestCase(JobId.Summoner, 72, 3, 300)]
    [TestCase(JobId.Summoner, 73, 3, 300)]
    [TestCase(JobId.Summoner, 74, 3, 300)]
    [TestCase(JobId.Arcanist, 72, 3, 300)]
    [TestCase(JobId.Summoner, 71, 3, 0)]
    [TestCase(JobId.Summoner, 10, 3874, 0)]
    [TestCase(JobId.Summoner, 0, 0, 0)]
    [TestCase(JobId.WhiteMage, 72, 3, 0)]
    [TestCase(JobId.Paladin, 70, 10, 1000)]
    public void ReadsMpFromTheActionsCostType(JobId job, int costType, int costValue, int expectedMp)
        => Assert.That(ManaHandler.BaseMpCost(job, costType, costValue), Is.EqualTo(expectedMp));
}
