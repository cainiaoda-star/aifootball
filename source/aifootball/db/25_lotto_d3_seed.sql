-- 福彩3D / 排列三 字典种子（可重复执行）
IF OBJECT_ID(N'dbo.LottoD3WuxingDigitMap', N'U') IS NULL
    RETURN;
GO

MERGE dbo.LottoD3WuxingDigitMap AS t
USING (VALUES
    ('W', '1,6'),
    ('F', '2,7'),
    ('M', '3,8'),
    ('G', '4,9'),
    ('T', '5,0')
) AS s (WuxingCode, DigitsCsv)
    ON t.WuxingCode = s.WuxingCode
WHEN MATCHED THEN UPDATE SET DigitsCsv = s.DigitsCsv
WHEN NOT MATCHED THEN INSERT (WuxingCode, DigitsCsv) VALUES (s.WuxingCode, s.DigitsCsv);
GO

IF OBJECT_ID(N'dbo.LottoD3ModeArchDict', N'U') IS NULL
    RETURN;
GO

MERGE dbo.LottoD3ModeArchDict AS t
USING (VALUES
    ('ARCH', 'SINGLE', N'单一出号', N'三位五行互异'),
    ('ARCH', 'PAIR', N'属性相同', N'两位五行相同'),
    ('ARCH', 'TRIPLE', N'三同', N'三位五行相同'),
    ('MODE', 'DIRECT_CTRL', N'直接克制', N'典型 A-C-D'),
    ('MODE', 'SHENG_KE', N'生克', N'木火金 / E-A-C'),
    ('MODE', 'FULL_OUT', N'完整出号', N'链前段直接出号'),
    ('MODE', 'BALANCE', N'制衡', N'克制链 0/4 位保护核心')
) AS s (DictKind, Code, NameZh, FormulaHint)
    ON t.DictKind = s.DictKind AND t.Code = s.Code
WHEN MATCHED THEN UPDATE SET NameZh = s.NameZh, FormulaHint = s.FormulaHint
WHEN NOT MATCHED THEN INSERT (DictKind, Code, NameZh, FormulaHint) VALUES (s.DictKind, s.Code, s.NameZh, s.FormulaHint);
GO

IF OBJECT_ID(N'dbo.LottoD3FilterProfile', N'U') IS NULL
    RETURN;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.LottoD3FilterProfile WHERE Name = N'默认稳健')
BEGIN
    INSERT INTO dbo.LottoD3FilterProfile (Name, SumMin, SumMax, SpanMin, SpanMax, IsActive)
    VALUES (N'默认稳健', 6, 21, 2, 8, 1);
END
GO
