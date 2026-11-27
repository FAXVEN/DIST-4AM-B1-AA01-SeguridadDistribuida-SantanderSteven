IF DB_ID(N'UsuariosDB') IS NULL CREATE DATABASE [UsuariosDB];
GO
USE [UsuariosDB];
GO
CREATE TABLE [Perfiles] (
    [UsuarioId] nvarchar(450) NOT NULL,
    [Nombre] nvarchar(120) NOT NULL,
    [Telefono] nvarchar(30) NULL,
    CONSTRAINT [PK_Perfiles] PRIMARY KEY ([UsuarioId])
);
GO



