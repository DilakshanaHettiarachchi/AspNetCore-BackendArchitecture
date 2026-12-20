CREATE TYPE [mock].[ApplicationRegisterBatchType] AS TABLE
(
    [RowIndex]            INT            NOT NULL,
    [Id]                  NVARCHAR(128)  NOT NULL,
    [NIC]                 VARCHAR(20)    NOT NULL,
    [NameWithInitials]    NVARCHAR(128)  NOT NULL,
    [DOB]                 DATE           NOT NULL,
    [Phone]               VARCHAR(20)    NOT NULL,
    [Email]               NVARCHAR(128)  NOT NULL,
    [Address]             NVARCHAR(256)  NOT NULL,
    [AppliedOccupationId] INT            NOT NULL,
    PRIMARY KEY CLUSTERED ([RowIndex] ASC)
);
GO