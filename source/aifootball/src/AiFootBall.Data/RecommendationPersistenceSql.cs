namespace AiFootBall.Data;

internal static class RecommendationPersistenceSql
{
    internal const string DeleteRecommendationsByBoardDate =
        @"DELETE FROM dbo.Recommendation
          WHERE Board = @b AND RecDate = @rd AND ActualResult IS NULL
            AND (MatchTime IS NULL OR MatchTime > SYSDATETIME())";

    internal const string DeleteVetoesByBoardDate =
        @"DELETE FROM dbo.RecommendationVeto
          WHERE Board = @b AND RecDate = @rd
            AND (MatchTime IS NULL OR MatchTime > SYSDATETIME())";
}