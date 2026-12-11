USE [MoneyCareDB];
GO
IF DB_NAME() <> N'MoneyCareDB'
    THROW 50001, N'Expected MoneyCareDB.', 1;
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.GiaoDichDinhKy', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.GiaoDichDinhKy (
            Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
            UserId int NOT NULL REFERENCES dbo.NguoiDung(UserId),
            MaDanhMuc int NOT NULL,
            Ten nvarchar(150) NOT NULL,
            SoTien decimal(18,2) NOT NULL CHECK (SoTien > 0),
            ChuKy nvarchar(10) NOT NULL CHECK (ChuKy IN (N'Tuan', N'Thang')),
            NgayDenHan date NOT NULL,
            NgayGoc int NOT NULL CHECK (NgayGoc BETWEEN 1 AND 31),
            HoatDong bit NOT NULL DEFAULT (1),
            CONSTRAINT UQ_GiaoDichDinhKy_Id_User UNIQUE (Id, UserId)
        );
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.GiaoDichDinhKy') AND name = N'UQ_GiaoDichDinhKy_Id_User')
        ALTER TABLE dbo.GiaoDichDinhKy ADD CONSTRAINT UQ_GiaoDichDinhKy_Id_User UNIQUE (Id, UserId);

    IF OBJECT_ID(N'dbo.ThongBao', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.ThongBao (
            Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
            UserId int NOT NULL REFERENCES dbo.NguoiDung(UserId),
            Khoa nvarchar(150) NOT NULL,
            NoiDung nvarchar(500) NOT NULL,
            LichId int NULL,
            NgayDenHan date NULL,
            DaDoc bit NOT NULL DEFAULT (0),
            DaXacNhan bit NOT NULL DEFAULT (0),
            NgayTao datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
            CONSTRAINT UQ_ThongBao UNIQUE (UserId, Khoa),
            CONSTRAINT FK_ThongBao_Lich FOREIGN KEY (LichId, UserId)
                REFERENCES dbo.GiaoDichDinhKy (Id, UserId)
        );
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
