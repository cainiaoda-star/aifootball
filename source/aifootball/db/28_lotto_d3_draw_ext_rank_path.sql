-- LottoD3DrawExt RankPath (core sheng chain rank 1-5 per digit)
IF OBJECT_ID(N'dbo.LottoD3DrawExt', N'U') IS NULL
    RETURN;
GO

IF COL_LENGTH('dbo.LottoD3DrawExt', 'RankPath') IS NULL
    ALTER TABLE dbo.LottoD3DrawExt ADD RankPath CHAR(3) NULL;
GO