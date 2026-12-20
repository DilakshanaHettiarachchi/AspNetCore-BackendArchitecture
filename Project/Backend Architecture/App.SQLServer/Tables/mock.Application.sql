CREATE TABLE [mock].[Application]
(
    [Id] NVARCHAR(128) NOT NULL, -- Switch to INT IDENTITY(1,1) if not using external string UIDs
    [Code] VARCHAR(50) NOT NULL,
    [NIC] VARCHAR(20) NOT NULL,
    [NameWithInitials] NVARCHAR(128) NOT NULL,
    [DOB] DATE NOT NULL,
    [Phone] VARCHAR(20) NOT NULL,
    [Email] NVARCHAR(128) NOT NULL,
    [Address] NVARCHAR(256) NOT NULL,
    [OccupationId] INT NOT NULL,
    [CreatedAt] DATETIME2(0) NOT NULL CONSTRAINT [DF_Application_CreatedAt] DEFAULT (SYSUTCDATETIME()),
    [RAWVERSION] ROWVERSION NOT NULL, 

    CONSTRAINT [PK_Application] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Application_Code] UNIQUE ([Code]),
    CONSTRAINT [UQ_Application_NIC] UNIQUE ([NIC]),
    CONSTRAINT [FK_Application_Occupation] FOREIGN KEY ([OccupationId]) 
        REFERENCES [mock].[Occupation]([Id])
);
GO

CREATE NONCLUSTERED INDEX [IX_Application_AppliedOccupationId]
ON [mock].[Application] ([OccupationId])
INCLUDE ([NameWithInitials], [NIC], [Phone], [Email]);
GO

CREATE NONCLUSTERED INDEX [IX_Application_NIC]
    ON [mock].[Application] ([NIC]);
GO

CREATE NONCLUSTERED INDEX [IX_Application_NameWithInitials]
    ON [mock].[Application] ([NameWithInitials]);
GO

CREATE NONCLUSTERED INDEX [IX_Application_Phone]
    ON [mock].[Application] ([Phone]);
GO