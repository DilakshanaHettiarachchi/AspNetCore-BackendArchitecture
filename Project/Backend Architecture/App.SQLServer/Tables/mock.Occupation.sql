CREATE TABLE [mock].[Occupation]
(
    [Id] INT NOT NULL IDENTITY(1,1),
    [Code] VARCHAR(50) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [Enabled] BIT NOT NULL CONSTRAINT [DF_Occupation_Enabled] DEFAULT (1),
    [Deleted] BIT NOT NULL CONSTRAINT [DF_Occupation_Deleted] DEFAULT (0),
    [CreatedAt] DATETIME2(0) NOT NULL CONSTRAINT [DF_Occupation_CreatedAt] DEFAULT (SYSUTCDATETIME()),
    [RAWVERSION] ROWVERSION NOT NULL, 

    CONSTRAINT [PK_Occupation] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Occupation_Code] UNIQUE ([Code])
);
GO
