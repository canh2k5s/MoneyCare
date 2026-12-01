/* ===========================================================
  ISSUE 11 (#25) - CHIA SE TAI CHINH GIA DINH / SQL SERVER
  Chạy trên CSDL đã tạo từ ThuChi.sql (30/11/2026).
  KHÔNG DROP, KHÔNG thay đổi bảng Thu/Chi/Ngân sách/Tiết kiệm.
  Bảng NhomGiaDinh và ThanhVienGiaDinh đã có trong ThuChi.sql.
  Chỉ tạo bảng chính sách, mặc định KHÔNG chia sẻ.
  SQL chạy lại được, không chèn chính sách từ dữ liệu cũ.
=========================================================== */
USE [MoneyCareDB];
GO

-- Không chạy vào database khác do sai USE.
IF DB_NAME() <> N'MoneyCareDB'
BEGIN
  RAISERROR(N'Chưa kết nối được MoneyCareDB.', 16, 1);
  RETURN;
END;
GO

-- Chỉ áp dụng sau khi các bảng nghiệp vụ và nhóm gia đình có sẵn.
IF OBJECT_ID(N'dbo.NguoiDung', N'U') IS NULL
 OR OBJECT_ID(N'dbo.NhomGiaDinh', N'U') IS NULL
 OR OBJECT_ID(N'dbo.ThanhVienGiaDinh', N'U') IS NULL
 OR OBJECT_ID(N'dbo.GiaoDich', N'U') IS NULL
 OR OBJECT_ID(N'dbo.DanhMuc', N'U') IS NULL
BEGIN
  RAISERROR(N'Thiếu bảng nền. Hãy dùng đúng CSDL trong ThuChi.sql.', 16, 1);
  RETURN;
END;
GO

-- Mỗi tài khoản đặt một chính sách riêng cho TỪNG nhóm họ tham gia.
IF OBJECT_ID(N'dbo.ChiaSeTaiChinh', N'U') IS NULL
BEGIN
  CREATE TABLE dbo.ChiaSeTaiChinh
  (
    MaChiaSe INT IDENTITY(1,1) NOT NULL
      CONSTRAINT PK_ChiaSeTaiChinh PRIMARY KEY,
    MaNhom INT NOT NULL,
    ChuSoHuuId INT NOT NULL,
    CheDo NVARCHAR(10) NOT NULL
      CONSTRAINT DF_ChiaSeTaiChinh_CheDo DEFAULT (N'RiengTu'),
    NgayCapNhat DATETIME2(0) NOT NULL
      CONSTRAINT DF_ChiaSeTaiChinh_Ngay DEFAULT (SYSDATETIME()),
    CONSTRAINT UQ_ChiaSeTaiChinh_Nhom_Chu UNIQUE (MaNhom, ChuSoHuuId),
    CONSTRAINT CK_ChiaSeTaiChinh_CheDo
      CHECK (CheDo IN (N'RiengTu', N'TongHop', N'ChiTiet')),
    -- Bảo đảm chủ dữ liệu thực sự là thành viên nhóm.
    CONSTRAINT FK_ChiaSeTaiChinh_ThanhVien
      FOREIGN KEY (MaNhom, ChuSoHuuId)
      REFERENCES dbo.ThanhVienGiaDinh(MaNhom, UserId)
  );
END;
GO

-- Xác nhận bảng đã tạo; chưa có dữ liệu thì chưa ai bị chia sẻ.
SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'ChiaSeTaiChinh'
ORDER BY ORDINAL_POSITION;
SELECT COUNT(*) AS SoChinhSachChiaSe FROM dbo.ChiaSeTaiChinh;
GO
