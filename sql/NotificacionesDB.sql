IF DB_ID(N'NotificacionesDB') IS NULL CREATE DATABASE [NotificacionesDB];
GO
USE [NotificacionesDB];
GO
CREATE TABLE [EnviosCorreo] (
    [Id] int NOT NULL IDENTITY,
    [Destinatario] nvarchar(254) NOT NULL,
    [Tipo] nvarchar(30) NOT NULL,
    [Estado] nvarchar(20) NOT NULL,
    [FechaUtc] datetime2 NOT NULL,
    CONSTRAINT [PK_EnviosCorreo] PRIMARY KEY ([Id])
);
GO



