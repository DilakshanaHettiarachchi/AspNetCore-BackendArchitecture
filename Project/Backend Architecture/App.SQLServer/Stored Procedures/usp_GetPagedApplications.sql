CREATE PROCEDURE [mock].[usp_GetPagedApplications]
    @FilterContent NVARCHAR(150) = NULL,
    @PageNumber    INT = 1,
    @PageSize      INT = 20
AS
BEGIN
    SET NOCOUNT ON;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 SET @PageSize = 20;
    IF @PageSize > 100 SET @PageSize = 100;

    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;
    DECLARE @TrimmedFilter NVARCHAR(150) = TRIM(ISNULL(@FilterContent, N''));

    -- =========================================================================
    -- CASE 1: NO FILTER (Direct Clustered Index Scan by Id DESC)
    -- =========================================================================
    IF LEN(@TrimmedFilter) = 0
    BEGIN
        -- 1. Total Count
        SELECT COUNT_BIG(1) AS TotalCount
        FROM [mock].[Application] WITH (NOLOCK);

        -- 2. Paged Data
        SELECT 
            p.[Code] AS [Id],
            p.[NIC],
            p.[NameWithInitials],
            CONVERT(VARCHAR(10), p.[DOB], 120) AS [DOB],
            p.[Phone],
            p.[Email],
            p.[Address],
            ISNULL(o.[Name], '') AS [OccupationName],
            p.[RAWVERSION]
        FROM [mock].[Application] p WITH (NOLOCK)
        LEFT JOIN [mock].[Occupation] o WITH (NOLOCK) ON p.[OccupationId] = o.[Id]
        ORDER BY p.[Id] DESC
        OFFSET @Offset ROWS
        FETCH NEXT @PageSize ROWS ONLY;
        RETURN;
    END

    -- =========================================================================
    -- CASE 2: HAS FILTER (Smart Routing + NO TempTable for high-match filters)
    -- =========================================================================
    DECLARE @PrefixPatternN NVARCHAR(155) = @TrimmedFilter + N'%';
    DECLARE @PrefixPatternV VARCHAR(155)  = CAST(@TrimmedFilter AS VARCHAR(150)) + '%';

    -- Is Filter has only Numbers ? (Phone / NIC)
    IF @TrimmedFilter NOT LIKE N'%[^0-9]%'
    BEGIN
        -- 1. Total Count
        SELECT (
            (SELECT COUNT_BIG(1) FROM [mock].[Application] WITH (NOLOCK) WHERE [Phone] LIKE @PrefixPatternV) +
            (SELECT COUNT_BIG(1) FROM [mock].[Application] WITH (NOLOCK) WHERE [NIC] LIKE @PrefixPatternV)
        ) AS TotalCount
        OPTION (RECOMPILE);

        -- 2. Paged Data (No TempTable! Writes = 0!)
        SELECT 
            p.[Code] AS [Id],
            p.[NIC],
            p.[NameWithInitials],
            CONVERT(VARCHAR(10), p.[DOB], 120) AS [DOB],
            p.[Phone],
            p.[Email],
            p.[Address],
            ISNULL(o.[Name], '') AS [OccupationName],
            p.[RAWVERSION]
        FROM (
            SELECT [Id] FROM [mock].[Application] WITH (NOLOCK) WHERE [Phone] LIKE @PrefixPatternV
            UNION
            SELECT [Id] FROM [mock].[Application] WITH (NOLOCK) WHERE [NIC] LIKE @PrefixPatternV
        ) f
        INNER JOIN [mock].[Application] p WITH (NOLOCK) ON f.[Id] = p.[Id]
        LEFT JOIN [mock].[Occupation] o WITH (NOLOCK) ON p.[OccupationId] = o.[Id]
        ORDER BY p.[Id] DESC
        OFFSET @Offset ROWS
        FETCH NEXT @PageSize ROWS ONLY
        OPTION (RECOMPILE);
        RETURN;
    END

    -- If Filter has String (NameWithInitials)
    -- 1. Total Count
    SELECT COUNT_BIG(1) AS TotalCount
    FROM [mock].[Application] WITH (NOLOCK)
    WHERE [NameWithInitials] LIKE @PrefixPatternN
    OPTION (RECOMPILE);

    -- 2. Paged Data
    SELECT 
        p.[Code] AS [Id],
        p.[NIC],
        p.[NameWithInitials],
        CONVERT(VARCHAR(10), p.[DOB], 120) AS [DOB],
        p.[Phone],
        p.[Email],
        p.[Address],
        ISNULL(o.[Name], '') AS [OccupationName],
        p.[RAWVERSION]
    FROM [mock].[Application] p WITH (NOLOCK)
    LEFT JOIN [mock].[Occupation] o WITH (NOLOCK) ON p.[OccupationId] = o.[Id]
    WHERE p.[NameWithInitials] LIKE @PrefixPatternN
    ORDER BY p.[Id] DESC
    OFFSET @Offset ROWS
    FETCH NEXT @PageSize ROWS ONLY
    OPTION (RECOMPILE);
END
GO