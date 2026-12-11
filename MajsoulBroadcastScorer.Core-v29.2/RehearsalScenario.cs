namespace MajsoulBroadcastScorer.Core.V27;

public enum RehearsalStep { Opening, Midgame, DecidingRound, Settlement, NewSeating }

public static class RehearsalScenario
{
    private const string FirstGame = "rehearsal-01";
    private const string SecondGame = "rehearsal-02";
    private static readonly string[] Names = ["青龙", "白虎", "朱雀", "玄武"];

    public static BroadcastApiState Create(RehearsalStep step, DateTimeOffset timestamp)
    {
        var (chang, ju, honba, sticks, scores) = step switch
        {
            RehearsalStep.Opening or RehearsalStep.NewSeating => (0, 0, 0, 0, new[] { 25000, 25000, 25000, 25000 }),
            RehearsalStep.Midgame => (0, 2, 1, 2, new[] { 35200, 28300, 20600, 13900 }),
            RehearsalStep.DecidingRound => (1, 3, 2, 1, new[] { 29000, 27000, 24500, 18500 }),
            RehearsalStep.Settlement => (1, 3, 2, 0, new[] { 29000, 33800, 24500, 12700 }),
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
        int[] accountOrder = step == RehearsalStep.NewSeating ? [2, 0, 3, 1] : [0, 1, 2, 3];
        var players = accountOrder.Select((index, seat) => new BroadcastPlayerState
        {
            Seat = seat,
            AccountId = 90029201 + index,
            Nickname = Names[index],
            TeamName = $"彩排 · {Names[index]}",
            Wind = (seat - ju + 4) % 4,
            Score = scores[seat],
            Riichi = step == RehearsalStep.Midgame && seat is 1 or 2 ||
                step == RehearsalStep.DecidingRound && seat == 1
        }).ToArray();
        var ended = step == RehearsalStep.Settlement;
        return new BroadcastApiState
        {
            Mode = "rehearsal",
            ServerTime = timestamp.ToUnixTimeMilliseconds(),
            Observe = new BroadcastObserveState
            {
                GameUuid = step == RehearsalStep.NewSeating ? SecondGame : FirstGame,
                Round = new BroadcastRoundInfo { Chang = chang, Ju = ju, Ben = honba },
                CurrentSeat = ended ? -1 : ju,
                RiichiSticks = sticks,
                Players = players,
                Ended = ended,
                FinalRanking = ended ? players.OrderByDescending(player => player.Score)
                    .Select((player, index) => new BroadcastFinalRankingState
                    {
                        Seat = player.Seat, Rank = index + 1, AccountId = player.AccountId,
                        Nickname = player.Nickname, TotalPoint = player.Score
                    }).ToArray() : []
            }
        };
    }
}
