namespace AiFootBall.Data;

internal static class BdSpfPickPersistenceSql
{
    internal const string DeleteUnsettledByPickDate =
        @"DELETE FROM dbo.FbBdSpfPick
          WHERE PickDate = @d AND Hit IS NULL AND SettledAt IS NULL
            AND (MatchTime IS NULL OR MatchTime > SYSDATETIME())";

    internal const string InsertPickIfNotExists =
        @"INSERT INTO dbo.FbBdSpfPick
            (PickDate, Kind, MatchId, MatchNo, LeagueName, HomeTeam, AwayTeam, MatchTime,
             Side, SideName, Odds, Handicap, HandicapSide, HandicapSideName,
             HandicapProbability, HandicapOdds, HandicapModelProb, HandicapMarketProb,
             FinalOdds, FinalAt, FinalSource, HitProbability, MarketProb,
             RatioHome, RatioAway, PnlIdxHome, PnlIdxAway, Reason, Confidence)
          SELECT @d, @kind, @mid, @no, @lg, @home, @away, @time,
                 @side, @sideName, @odds, @hcp, @hside, @hsideName,
                 @hprob, @hodds, @hmodel, @hmarket,
                 @fo, @fa, @fs, @hit, @market,
                 @rh, @ra, @ph, @pa, @reason, @conf
          WHERE NOT EXISTS (
            SELECT 1 FROM dbo.FbBdSpfPick x
            WHERE x.PickDate = @d AND x.MatchId = @mid AND x.Kind = @kind)";
}