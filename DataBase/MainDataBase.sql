/* ============================================================================
   Online Chess Game - NT106 (Nhóm 10)
   File: DataBase/MainDataBase.sql
   Hệ quản trị CSDL: Microsoft SQL Server (2016 SP1 trở lên / SSMS)
   Mô tả: Khởi tạo cơ sở dữ liệu, các bảng, ràng buộc toàn vẹn, chỉ mục (Index),
          View và Stored Procedure khớp với kiến trúc ChessSever & Shared.
   ============================================================================ */

SET NOCOUNT ON;
GO

/* ============================================================================
   1. KHỞI TẠO DATABASE
   ============================================================================ */
IF DB_ID(N'OnlineChessDB') IS NULL
BEGIN
    CREATE DATABASE [OnlineChessDB];
END;
GO

USE [OnlineChessDB];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ============================================================================
   2. TẠO CÁC BẢNG (TABLES)
   ============================================================================ */

-- ----------------------------------------------------------------------------
-- 2.1. Bảng Accounts: Quản lý tài khoản, xác thực PBKDF2 & thông số xếp hạng
-- Khớp trực tiếp với record Account và interface IAccountStore (ChessSever/Accounts/Account.cs)
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.Accounts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Accounts
    (
        -- Guid.NewGuid().ToString("N") -> đúng 32 ký tự hex
        Id              CHAR(32)                                       NOT NULL,

        -- 3-20 ký tự ASCII (chữ cái, số, gạch dưới). Collation CI đảm bảo tìm kiếm & UNIQUE không phân biệt hoa/thường
        Username        VARCHAR(20)  COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,

        -- Email đã chuẩn hóa chữ thường (tối đa 254 ký tự theo RFC 5321)
        Email           NVARCHAR(254) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,

        -- Salt 16 byte (Base64 = 24 ký tự) & Hash 32 byte PBKDF2-HMAC-SHA256 (Base64 = 44 ký tự)
        Salt            VARCHAR(64)                                    NOT NULL,
        PasswordHash    VARCHAR(64)                                    NOT NULL,
        Iterations      INT                                            NOT NULL
            CONSTRAINT DF_Accounts_Iterations DEFAULT (600000),

        -- SecurityStamp (32 ký tự hex): dùng để kiểm tra đổi mật khẩu nguyên tử (optimistic concurrency)
        SecurityStamp   CHAR(32)                                       NOT NULL,

        -- Hồ sơ cá nhân & thống kê xếp hạng
        DisplayName     NVARCHAR(50)                                   NULL,
        AvatarUrl       NVARCHAR(255)                                  NULL,
        Elo             INT                                            NOT NULL
            CONSTRAINT DF_Accounts_Elo DEFAULT (1200),
        Wins            INT                                            NOT NULL
            CONSTRAINT DF_Accounts_Wins DEFAULT (0),
        Losses          INT                                            NOT NULL
            CONSTRAINT DF_Accounts_Losses DEFAULT (0),
        Draws           INT                                            NOT NULL
            CONSTRAINT DF_Accounts_Draws DEFAULT (0),

        CreatedAt       DATETIMEOFFSET(3)                              NOT NULL
            CONSTRAINT DF_Accounts_CreatedAt DEFAULT (SYSDATETIMEOFFSET()),
        UpdatedAt       DATETIMEOFFSET(3)                              NOT NULL
            CONSTRAINT DF_Accounts_UpdatedAt DEFAULT (SYSDATETIMEOFFSET()),

        CONSTRAINT PK_Accounts PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_Accounts_Username UNIQUE (Username),
        CONSTRAINT UQ_Accounts_Email UNIQUE (Email),

        CONSTRAINT CK_Accounts_Id_Length CHECK (DATALENGTH(Id) = 32),
        CONSTRAINT CK_Accounts_SecurityStamp_Length CHECK (DATALENGTH(SecurityStamp) = 32),
        CONSTRAINT CK_Accounts_Username_Format CHECK (
            LEN(Username) BETWEEN 3 AND 20
            AND Username COLLATE Latin1_General_BIN2 NOT LIKE '%[^A-Za-z0-9_]%'
        ),
        CONSTRAINT CK_Accounts_Email_Format CHECK (
            LEN(Email) BETWEEN 3 AND 254
            AND Email LIKE '%_@_%.%'
            AND Email NOT LIKE '% %'
        ),
        CONSTRAINT CK_Accounts_Iterations CHECK (Iterations >= 100000),
        CONSTRAINT CK_Accounts_Stats CHECK (
            Elo >= 0 AND Wins >= 0 AND Losses >= 0 AND Draws >= 0
        )
    );
END;
GO

-- ----------------------------------------------------------------------------
-- 2.2. Bảng Matches: Lưu thông tin phòng đấu, trạng thái & kết quả trận đấu
-- Khớp với GameRoom.cs & MatchState trong Shared/Contracts.cs
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.Matches', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Matches
    (
        Id              CHAR(32)          NOT NULL,
        WhiteUserId     CHAR(32)          NOT NULL,
        BlackUserId     CHAR(32)          NOT NULL,

        -- Trạng thái theo giao thức TCP v1: awaitingReady -> active -> finished / aborted
        Status          VARCHAR(20)       NOT NULL
            CONSTRAINT DF_Matches_Status DEFAULT ('awaitingReady'),

        -- Tên bộ luật do máy chủ cung cấp
        RulesMode       VARCHAR(30)       NOT NULL
            CONSTRAINT DF_Matches_RulesMode DEFAULT ('Standard'),

        -- Số phiên bản trạng thái trận đấu (tăng khi Ready / Move / End)
        Version         INT               NOT NULL
            CONSTRAINT DF_Matches_Version DEFAULT (0),

        -- Bàn cờ 64 ký tự theo thứ tự a1..h1, a2..h2, ..., a8..h8; '.' là ô trống
        CurrentBoard    CHAR(64)          NOT NULL
            CONSTRAINT DF_Matches_CurrentBoard DEFAULT ('RNBQKBNRPPPPPPPP................................pppppppprnbqkbnr'),

        SideToMove      VARCHAR(5)        NOT NULL
            CONSTRAINT DF_Matches_SideToMove DEFAULT ('white'),

        -- Tổng số nửa nước đi (ply) đã thực hiện
        Ply             INT               NOT NULL
            CONSTRAINT DF_Matches_Ply DEFAULT (0),

        -- NULL nếu trận đang diễn ra, hòa (Draw/Stalemate) hoặc bị hủy (aborted)
        WinnerId        CHAR(32)          NULL,

        -- Lý do kết thúc (vd: Checkmate, Stalemate, Draw, Resigned, ReadyTimeout, OpponentLeft, PasswordChanged)
        EndReason       VARCHAR(50)       NULL,

        -- Lưu Elo trước trận & biến động Elo sau trận để hiển thị lịch sử
        WhiteEloBefore  INT               NULL,
        BlackEloBefore  INT               NULL,
        WhiteEloDelta   INT               NULL,
        BlackEloDelta   INT               NULL,

        ReadyDeadline   DATETIMEOFFSET(3) NULL,
        CreatedAt       DATETIMEOFFSET(3) NOT NULL
            CONSTRAINT DF_Matches_CreatedAt DEFAULT (SYSDATETIMEOFFSET()),
        StartedAt       DATETIMEOFFSET(3) NULL,
        EndedAt         DATETIMEOFFSET(3) NULL,

        CONSTRAINT PK_Matches PRIMARY KEY CLUSTERED (Id),

        CONSTRAINT FK_Matches_WhiteUser FOREIGN KEY (WhiteUserId)
            REFERENCES dbo.Accounts (Id) ON DELETE NO ACTION,
        CONSTRAINT FK_Matches_BlackUser FOREIGN KEY (BlackUserId)
            REFERENCES dbo.Accounts (Id) ON DELETE NO ACTION,
        CONSTRAINT FK_Matches_Winner FOREIGN KEY (WinnerId)
            REFERENCES dbo.Accounts (Id) ON DELETE NO ACTION,

        CONSTRAINT CK_Matches_Id_Length CHECK (DATALENGTH(Id) = 32),
        CONSTRAINT CK_Matches_DistinctPlayers CHECK (WhiteUserId <> BlackUserId),
        CONSTRAINT CK_Matches_Status CHECK (Status IN ('awaitingReady', 'active', 'finished', 'aborted')),
        CONSTRAINT CK_Matches_SideToMove CHECK (SideToMove IN ('white', 'black')),
        CONSTRAINT CK_Matches_Board_Length CHECK (DATALENGTH(CurrentBoard) = 64),
        CONSTRAINT CK_Matches_Version_Ply CHECK (Version >= 0 AND Ply >= 0),
        CONSTRAINT CK_Matches_Winner_Member CHECK (
            WinnerId IS NULL OR WinnerId = WhiteUserId OR WinnerId = BlackUserId
        ),
        CONSTRAINT CK_Matches_Winner_Status CHECK (
            WinnerId IS NULL OR Status = 'finished'
        )
    );
END;
GO

-- ----------------------------------------------------------------------------
-- 2.3. Bảng MatchMoves: Lưu lịch sử từng nước đi để xem lại (Replay)
-- Khớp với MoveRequest & ChessPosition
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.MatchMoves', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MatchMoves
    (
        MatchId         CHAR(32)          NOT NULL,
        Ply             INT               NOT NULL,   -- Nửa nước đi thứ 1, 2, 3...
        PlayerId        CHAR(32)          NOT NULL,
        Side            VARCHAR(5)        NOT NULL,   -- 'white' hoặc 'black'
        FromSquare      CHAR(2)           NOT NULL,   -- a1..h8
        ToSquare        CHAR(2)           NOT NULL,   -- a1..h8
        Promotion       CHAR(1)           NULL,       -- Q, R, B, N (nếu phong cấp)
        Notation        VARCHAR(16)       NULL,       -- Ký hiệu SAN/UCI (tùy chọn, vd: e4, Nf3, O-O)
        BoardAfter      CHAR(64)          NOT NULL,   -- Trạng thái bàn cờ 64 ký tự sau nước đi
        PlayedAt        DATETIMEOFFSET(3) NOT NULL
            CONSTRAINT DF_MatchMoves_PlayedAt DEFAULT (SYSDATETIMEOFFSET()),

        -- Khóa chính ghép (MatchId, Ply) tối ưu truy vấn đọc nước đi theo thứ tự
        CONSTRAINT PK_MatchMoves PRIMARY KEY CLUSTERED (MatchId, Ply),

        CONSTRAINT FK_MatchMoves_Match FOREIGN KEY (MatchId)
            REFERENCES dbo.Matches (Id) ON DELETE CASCADE,
        CONSTRAINT FK_MatchMoves_Player FOREIGN KEY (PlayerId)
            REFERENCES dbo.Accounts (Id) ON DELETE NO ACTION,

        CONSTRAINT CK_MatchMoves_Ply CHECK (Ply >= 1),
        CONSTRAINT CK_MatchMoves_Side CHECK (Side IN ('white', 'black')),
        CONSTRAINT CK_MatchMoves_FromSquare CHECK (FromSquare COLLATE Latin1_General_BIN2 LIKE '[a-h][1-8]'),
        CONSTRAINT CK_MatchMoves_ToSquare CHECK (ToSquare COLLATE Latin1_General_BIN2 LIKE '[a-h][1-8]'),
        CONSTRAINT CK_MatchMoves_Promotion CHECK (
            Promotion IS NULL OR UPPER(Promotion) IN ('Q', 'R', 'B', 'N')
        ),
        CONSTRAINT CK_MatchMoves_BoardAfter_Length CHECK (DATALENGTH(BoardAfter) = 64)
    );
END;
GO

-- ----------------------------------------------------------------------------
-- 2.4. Bảng MatchChats: Lưu tin nhắn trong trận đấu (hỗ trợ tiếng Việt & Unicode)
-- Khớp với ChatRequest & GameCoordinator.Chat (giới hạn 1..500 ký tự)
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.MatchChats', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MatchChats
    (
        Id              BIGINT            IDENTITY(1, 1) NOT NULL,
        MatchId         CHAR(32)          NOT NULL,
        SenderId        CHAR(32)          NOT NULL,
        Content         NVARCHAR(500)     NOT NULL,
        SentAt          DATETIMEOFFSET(3) NOT NULL
            CONSTRAINT DF_MatchChats_SentAt DEFAULT (SYSDATETIMEOFFSET()),

        CONSTRAINT PK_MatchChats PRIMARY KEY CLUSTERED (Id),

        CONSTRAINT FK_MatchChats_Match FOREIGN KEY (MatchId)
            REFERENCES dbo.Matches (Id) ON DELETE CASCADE,
        CONSTRAINT FK_MatchChats_Sender FOREIGN KEY (SenderId)
            REFERENCES dbo.Accounts (Id) ON DELETE NO ACTION,

        CONSTRAINT CK_MatchChats_Content CHECK (LEN(LTRIM(RTRIM(Content))) BETWEEN 1 AND 500)
    );
END;
GO

/* ============================================================================
   3. CHỈ MỤC TỐI ƯU TRUY VẤN (INDEXES)
   ============================================================================ */

-- Hỗ trợ truy vấn Bảng xếp hạng nhanh theo Elo giảm dần
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_Accounts_Leaderboard' AND object_id = OBJECT_ID(N'dbo.Accounts')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_Accounts_Leaderboard
        ON dbo.Accounts (Elo DESC, Wins DESC, Losses ASC)
        INCLUDE (Username, DisplayName, Draws);
END;
GO

-- Hỗ trợ truy vấn lịch sử trận đấu của một người chơi (cầm quân Trắng)
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_Matches_WhiteUserId_EndedAt' AND object_id = OBJECT_ID(N'dbo.Matches')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_Matches_WhiteUserId_EndedAt
        ON dbo.Matches (WhiteUserId, EndedAt DESC)
        INCLUDE (BlackUserId, Status, WinnerId, EndReason, RulesMode, Ply, StartedAt);
END;
GO

-- Hỗ trợ truy vấn lịch sử trận đấu của một người chơi (cầm quân Đen)
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_Matches_BlackUserId_EndedAt' AND object_id = OBJECT_ID(N'dbo.Matches')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_Matches_BlackUserId_EndedAt
        ON dbo.Matches (BlackUserId, EndedAt DESC)
        INCLUDE (WhiteUserId, Status, WinnerId, EndReason, RulesMode, Ply, StartedAt);
END;
GO

-- Hỗ trợ lọc trận đang hoạt động / chờ sẵn sàng
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_Matches_Status' AND object_id = OBJECT_ID(N'dbo.Matches')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_Matches_Status
        ON dbo.Matches (Status, CreatedAt DESC);
END;
GO

-- Hỗ trợ tải lịch sử chat của một trận đấu theo thời gian
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_MatchChats_MatchId_SentAt' AND object_id = OBJECT_ID(N'dbo.MatchChats')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_MatchChats_MatchId_SentAt
        ON dbo.MatchChats (MatchId, SentAt ASC, Id ASC)
        INCLUDE (SenderId, Content);
END;
GO

/* ============================================================================
   4. VIEWS PHỤC VỤ BẢNG XẾP HẠNG & LỊCH SỬ TRẬN ĐẤU
   ============================================================================ */

-- 4.1. Bảng xếp hạng người chơi
CREATE OR ALTER VIEW dbo.vw_Leaderboard
AS
SELECT
    ROW_NUMBER() OVER (ORDER BY a.Elo DESC, a.Wins DESC, a.Losses ASC, a.CreatedAt ASC) AS RankPosition,
    a.Id,
    a.Username,
    COALESCE(NULLIF(LTRIM(RTRIM(a.DisplayName)), N''), a.Username) AS DisplayName,
    a.Elo,
    a.Wins,
    a.Losses,
    a.Draws,
    (a.Wins + a.Losses + a.Draws) AS TotalGames,
    CASE
        WHEN (a.Wins + a.Losses + a.Draws) = 0 THEN CAST(0.00 AS DECIMAL(5, 2))
        ELSE CAST(ROUND(100.0 * a.Wins / (a.Wins + a.Losses + a.Draws), 2) AS DECIMAL(5, 2))
    END AS WinRatePercent
FROM dbo.Accounts AS a;
GO

-- Hồ sơ và kết bạn. Mỗi cặp dùng một khóa chuẩn cho cả hai chiều lời mời.
IF COL_LENGTH('dbo.Accounts','AvatarBytes') IS NULL
    ALTER TABLE dbo.Accounts ADD AvatarBytes VARBINARY(MAX) NULL;
GO
IF OBJECT_ID(N'dbo.Friendships', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Friendships (
        FirstId CHAR(32) NOT NULL REFERENCES dbo.Accounts(Id),
        SecondId CHAR(32) NOT NULL REFERENCES dbo.Accounts(Id),
        SenderId CHAR(32) NOT NULL,
        Accepted BIT NOT NULL DEFAULT 0,
        PRIMARY KEY (FirstId, SecondId),
        CHECK (FirstId < SecondId AND SenderId IN (FirstId,SecondId))
    );
    CREATE INDEX IX_Friendships_Second ON dbo.Friendships(SecondId, FirstId);
END;
GO

-- 4.2. Tổng hợp lịch sử trận đấu kèm tên người chơi
IF COL_LENGTH('dbo.Matches', 'MatchMode') IS NULL
    ALTER TABLE dbo.Matches ADD MatchMode VARCHAR(10) NOT NULL CONSTRAINT DF_Matches_MatchMode DEFAULT ('ranked')
        CONSTRAINT CK_Matches_MatchMode CHECK (MatchMode IN ('ranked','casual','private'));
GO

CREATE OR ALTER VIEW dbo.vw_MatchHistory
AS
SELECT
    m.Id AS MatchId,
    m.Status,
    m.RulesMode,
    m.MatchMode,
    m.WhiteUserId,
    w.Username AS WhiteUsername,
    m.BlackUserId,
    b.Username AS BlackUsername,
    m.WinnerId,
    win.Username AS WinnerUsername,
    m.EndReason,
    m.Ply AS TotalPlies,
    m.WhiteEloBefore,
    m.WhiteEloDelta,
    m.BlackEloBefore,
    m.BlackEloDelta,
    m.CurrentBoard AS FinalBoard,
    m.CreatedAt,
    m.StartedAt,
    m.EndedAt,
    CASE
        WHEN m.StartedAt IS NOT NULL AND m.EndedAt IS NOT NULL
            THEN DATEDIFF(SECOND, m.StartedAt, m.EndedAt)
        ELSE NULL
    END AS DurationSeconds
FROM dbo.Matches AS m
INNER JOIN dbo.Accounts AS w   ON w.Id = m.WhiteUserId
INNER JOIN dbo.Accounts AS b   ON b.Id = m.BlackUserId
LEFT  JOIN dbo.Accounts AS win ON win.Id = m.WinnerId;
GO

/* ============================================================================
   5. STORED PROCEDURES HỖ TRỢ TÍCH HỢP CHESSSEVER
   ============================================================================ */

-- ----------------------------------------------------------------------------
-- 5.1. Tạo tài khoản mới (IAccountStore.CreateAsync)
-- Lưu ý: Nếu trùng Username hoặc Email, SQL Server ném lỗi 2627/2601 để C# map sang ACCOUNT_EXISTS.
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE dbo.sp_Account_Create
    @Id            CHAR(32),
    @Username      VARCHAR(20),
    @Email         NVARCHAR(254),
    @Salt          VARCHAR(64),
    @PasswordHash  VARCHAR(64),
    @Iterations    INT,
    @SecurityStamp CHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.Accounts
        (Id, Username, Email, Salt, PasswordHash, Iterations, SecurityStamp)
    VALUES
        (@Id, @Username, LOWER(@Email), @Salt, @PasswordHash, @Iterations, @SecurityStamp);
END;
GO

-- ----------------------------------------------------------------------------
-- 5.2. Đổi mật khẩu nguyên tử theo expectedStamp (IAccountStore.ReplacePasswordAsync)
-- Trả về RowsAffected = 1 nếu thành công, 0 nếu sai Id hoặc SecurityStamp đã đổi.
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE dbo.sp_Account_ReplacePassword
    @Id               CHAR(32),
    @ExpectedStamp    CHAR(32),
    @NewSalt          VARCHAR(64),
    @NewPasswordHash  VARCHAR(64),
    @NewIterations    INT,
    @NewSecurityStamp CHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Accounts
    SET
        Salt          = @NewSalt,
        PasswordHash  = @NewPasswordHash,
        Iterations    = @NewIterations,
        SecurityStamp = @NewSecurityStamp,
        UpdatedAt     = SYSDATETIMEOFFSET()
    WHERE Id = @Id
      AND SecurityStamp = @ExpectedStamp;

    SELECT @@ROWCOUNT AS RowsAffected;
END;
GO

-- ----------------------------------------------------------------------------
-- 5.3. Ghi nhận một nước đi hợp lệ & đồng bộ trạng thái bảng Matches
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE dbo.sp_Match_RecordMove
    @MatchId     CHAR(32),
    @ExpectedVersion INT,
    @Ply         INT,
    @PlayerId    CHAR(32),
    @Side        VARCHAR(5),
    @FromSquare  CHAR(2),
    @ToSquare    CHAR(2),
    @Promotion   CHAR(1) = NULL,
    @Notation    VARCHAR(16) = NULL,
    @BoardAfter  CHAR(64),
    @NextSide    VARCHAR(5),
    @NewVersion  INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    UPDATE dbo.Matches
    SET
        CurrentBoard = @BoardAfter,
        SideToMove   = @NextSide,
        Ply          = @Ply,
        Version      = @NewVersion
    WHERE Id = @MatchId
      AND Status = 'active'
      AND Version = @ExpectedVersion
      AND @NewVersion = Version + 1
      AND @NextSide <> @Side
      AND SideToMove = @Side
      AND Ply = @Ply - 1
      AND ((@Side = 'white' AND WhiteUserId = @PlayerId)
        OR (@Side = 'black' AND BlackUserId = @PlayerId));

    IF @@ROWCOUNT = 0
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, N'Trận đấu không tồn tại, đã thay đổi, không ở trạng thái active hoặc sai người đi.', 1;
    END;

    INSERT INTO dbo.MatchMoves
        (MatchId, Ply, PlayerId, Side, FromSquare, ToSquare, Promotion, Notation, BoardAfter)
    VALUES
        (@MatchId, @Ply, @PlayerId, @Side, @FromSquare, @ToSquare, @Promotion, @Notation, @BoardAfter);

    COMMIT TRANSACTION;
END;
GO

-- ----------------------------------------------------------------------------
-- 5.4. Kết thúc trận đấu & cập nhật thống kê Wins/Losses/Draws/Elo (K = 32)
-- Chỉ tính điểm Elo & thắng/thua/hòa khi @Status = 'finished'.
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE dbo.sp_Match_Complete
    @MatchId     CHAR(32),
    @Status      VARCHAR(20),      -- 'finished' hoặc 'aborted'
    @EndReason   VARCHAR(50),
    @WinnerId    CHAR(32) = NULL,
    @NewVersion  INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Status NOT IN ('finished', 'aborted')
    BEGIN
        THROW 50002, N'Trạng thái kết thúc phải là finished hoặc aborted.', 1;
    END;

    BEGIN TRANSACTION;

    DECLARE @WhiteUserId CHAR(32);
    DECLARE @BlackUserId CHAR(32);
    DECLARE @CurrentStatus VARCHAR(20);
    DECLARE @Mode VARCHAR(10);

    SELECT
        @WhiteUserId   = WhiteUserId,
        @BlackUserId   = BlackUserId,
        @CurrentStatus = Status,
        @Mode = MatchMode
    FROM dbo.Matches WITH (UPDLOCK, HOLDLOCK)
    WHERE Id = @MatchId;

    -- Idempotent: nếu không tìm thấy hoặc trận đã kết thúc thì thoát an toàn
    IF @CurrentStatus IS NULL OR @CurrentStatus NOT IN ('awaitingReady', 'active')
    BEGIN
        COMMIT TRANSACTION;
        RETURN;
    END;

    DECLARE @WhiteElo INT = NULL;
    DECLARE @BlackElo INT = NULL;
    DECLARE @WhiteDelta INT = NULL;
    DECLARE @BlackDelta INT = NULL;

    IF @Status = 'finished'
    BEGIN
        IF @WinnerId IS NOT NULL AND @WinnerId NOT IN (@WhiteUserId, @BlackUserId)
        BEGIN
            ROLLBACK TRANSACTION;
            THROW 50003, N'WinnerId không thuộc hai người chơi trong trận đấu.', 1;
        END;

        -- Khóa theo thứ tự Id tăng dần để tránh deadlock khi 2 trận kết thúc song song
        IF @WhiteUserId < @BlackUserId
        BEGIN
            SELECT @WhiteElo = Elo FROM dbo.Accounts WITH (UPDLOCK, ROWLOCK) WHERE Id = @WhiteUserId;
            SELECT @BlackElo = Elo FROM dbo.Accounts WITH (UPDLOCK, ROWLOCK) WHERE Id = @BlackUserId;
        END
        ELSE
        BEGIN
            SELECT @BlackElo = Elo FROM dbo.Accounts WITH (UPDLOCK, ROWLOCK) WHERE Id = @BlackUserId;
            SELECT @WhiteElo = Elo FROM dbo.Accounts WITH (UPDLOCK, ROWLOCK) WHERE Id = @WhiteUserId;
        END;

        DECLARE @WhiteScore FLOAT =
            CASE
                WHEN @WinnerId = @WhiteUserId THEN 1.0
                WHEN @WinnerId = @BlackUserId THEN 0.0
                ELSE 0.5
            END;

        DECLARE @ExpectedWhite FLOAT =
            1.0 / (1.0 + POWER(CAST(10 AS FLOAT), CAST(@BlackElo - @WhiteElo AS FLOAT) / 400.0));

        SET @WhiteDelta = CASE WHEN @Mode = 'ranked' THEN CAST(ROUND(32.0 * (@WhiteScore - @ExpectedWhite), 0) AS INT) ELSE 0 END;
        SET @BlackDelta = -@WhiteDelta;

        UPDATE dbo.Accounts
        SET
            Elo       = CASE WHEN Elo + @WhiteDelta < 0 THEN 0 ELSE Elo + @WhiteDelta END,
            Wins      = Wins   + CASE WHEN @WinnerId = @WhiteUserId THEN 1 ELSE 0 END,
            Losses    = Losses + CASE WHEN @WinnerId = @BlackUserId THEN 1 ELSE 0 END,
            Draws     = Draws  + CASE WHEN @WinnerId IS NULL        THEN 1 ELSE 0 END,
            UpdatedAt = SYSDATETIMEOFFSET()
        WHERE Id = @WhiteUserId;

        UPDATE dbo.Accounts
        SET
            Elo       = CASE WHEN Elo + @BlackDelta < 0 THEN 0 ELSE Elo + @BlackDelta END,
            Wins      = Wins   + CASE WHEN @WinnerId = @BlackUserId THEN 1 ELSE 0 END,
            Losses    = Losses + CASE WHEN @WinnerId = @WhiteUserId THEN 1 ELSE 0 END,
            Draws     = Draws  + CASE WHEN @WinnerId IS NULL        THEN 1 ELSE 0 END,
            UpdatedAt = SYSDATETIMEOFFSET()
        WHERE Id = @BlackUserId;
    END;

    UPDATE dbo.Matches
    SET
        Status         = @Status,
        EndReason      = @EndReason,
        WinnerId       = CASE WHEN @Status = 'finished' THEN @WinnerId ELSE NULL END,
        Version        = @NewVersion,
        WhiteEloBefore = @WhiteElo,
        BlackEloBefore = @BlackElo,
        WhiteEloDelta  = @WhiteDelta,
        BlackEloDelta  = @BlackDelta,
        EndedAt        = SYSDATETIMEOFFSET()
    WHERE Id = @MatchId;

    COMMIT TRANSACTION;
END;
GO

-- ----------------------------------------------------------------------------
-- 5.5. Lấy lịch sử trận đấu có phân trang của một người chơi
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE dbo.sp_Player_GetMatchHistory
    @UserId     CHAR(32),
    @PageNumber INT = 1,
    @PageSize   INT = 20
AS
BEGIN
    SET NOCOUNT ON;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 OR @PageSize > 100 SET @PageSize = 20;

    SELECT
        h.MatchId,
        h.Status,
        h.RulesMode,
        h.WhiteUserId,
        h.WhiteUsername,
        h.BlackUserId,
        h.BlackUsername,
        h.WinnerId,
        h.WinnerUsername,
        h.EndReason,
        h.TotalPlies,
        h.WhiteEloDelta,
        h.BlackEloDelta,
        h.StartedAt,
        h.EndedAt,
        h.DurationSeconds
    FROM dbo.vw_MatchHistory AS h
    WHERE (h.WhiteUserId = @UserId OR h.BlackUserId = @UserId)
      AND h.Status IN ('finished', 'aborted')
    ORDER BY COALESCE(h.EndedAt, h.CreatedAt) DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

-- ----------------------------------------------------------------------------
-- 5.6. Lấy toàn bộ dữ liệu xem lại (Replay) của một trận đấu
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE dbo.sp_Match_GetReplay
    @MatchId CHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    -- Result set 1: Thông tin trận đấu
    SELECT *
    FROM dbo.vw_MatchHistory
    WHERE MatchId = @MatchId;

    -- Result set 2: Danh sách nước đi theo thứ tự Ply
    SELECT
        Ply,
        PlayerId,
        Side,
        FromSquare,
        ToSquare,
        Promotion,
        Notation,
        BoardAfter,
        PlayedAt
    FROM dbo.MatchMoves
    WHERE MatchId = @MatchId
    ORDER BY Ply ASC;
END;
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('dbo.Accounts') AND name='Email' AND system_type_id=167)
BEGIN
    BEGIN TRANSACTION;
    ALTER TABLE dbo.Accounts DROP CONSTRAINT UQ_Accounts_Email, CK_Accounts_Email_Format;
    ALTER TABLE dbo.Accounts ALTER COLUMN Email NVARCHAR(254) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL;
    ALTER TABLE dbo.Accounts ADD CONSTRAINT UQ_Accounts_Email UNIQUE (Email),
        CONSTRAINT CK_Accounts_Email_Format CHECK (LEN(Email) BETWEEN 3 AND 254 AND Email LIKE '%_@_%.%' AND Email NOT LIKE '% %');
    COMMIT TRANSACTION;
END;
GO
IF OBJECT_ID('dbo.MatchAnalysis','U') IS NULL
    CREATE TABLE dbo.MatchAnalysis (
        MatchId CHAR(32) PRIMARY KEY REFERENCES dbo.Matches(Id) ON DELETE CASCADE,
        Payload NVARCHAR(MAX) NOT NULL CHECK (ISJSON(Payload)=1));
IF OBJECT_ID('dbo.ModerationViolations','U') IS NULL
    CREATE TABLE dbo.ModerationViolations (
        Id BIGINT IDENTITY PRIMARY KEY, UserId CHAR(32) NOT NULL REFERENCES dbo.Accounts(Id),
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(), MutedUntil DATETIMEOFFSET NULL);
GO
IF OBJECT_ID('dbo.PracticeGames','U') IS NULL
BEGIN
    CREATE TABLE dbo.PracticeGames (
        Id CHAR(32) PRIMARY KEY,
        UserId CHAR(32) NOT NULL REFERENCES dbo.Accounts(Id),
        HumanWhite BIT NOT NULL,
        Difficulty INT NOT NULL CHECK (Difficulty BETWEEN 1 AND 4),
        Result VARCHAR(7) NOT NULL CHECK (Result IN ('1-0','0-1','1/2-1/2')),
        EndReason VARCHAR(50) NOT NULL,
        EndedAt DATETIMEOFFSET NOT NULL,
        Moves NVARCHAR(MAX) NOT NULL CHECK (ISJSON(Moves)=1),
        Analysis NVARCHAR(MAX) NULL CHECK (ISJSON(Analysis)=1));
    CREATE INDEX IX_PracticeGames_History ON dbo.PracticeGames(UserId, EndedAt DESC);
END;
GO
IF OBJECT_ID('dbo.ModerationActions','U') IS NULL
BEGIN
    CREATE TABLE dbo.ModerationActions (
        Id BIGINT IDENTITY PRIMARY KEY,
        UserId CHAR(32) NOT NULL REFERENCES dbo.Accounts(Id),
        ActionName VARCHAR(12) NOT NULL CHECK (ActionName IN ('Warn','Mute','Unmute')),
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        MutedUntil DATETIMEOFFSET NULL);
    CREATE INDEX IX_ModerationActions_User ON dbo.ModerationActions(UserId, Id DESC);
END;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.ModerationViolations') AND name='IX_Violations_Created')
    CREATE INDEX IX_Violations_Created ON dbo.ModerationViolations(CreatedAt,UserId) INCLUDE(MutedUntil);
GO
CREATE OR ALTER VIEW dbo.vw_ChatRestrictions AS
WITH Recent AS (
    SELECT UserId, COUNT(*) AS Strikes, MAX(MutedUntil) AS MutedUntil
    FROM dbo.ModerationViolations WHERE CreatedAt>DATEADD(hour,-1,SYSDATETIMEOFFSET()) GROUP BY UserId
), Manual AS (
    SELECT UserId,MutedUntil,ROW_NUMBER() OVER(PARTITION BY UserId ORDER BY Id DESC) AS Seq
    FROM dbo.ModerationActions WHERE ActionName IN ('Mute','Unmute')
)
SELECT COALESCE(r.UserId,m.UserId) AS UserId,ISNULL(r.Strikes,0) AS Strikes,
    CASE WHEN r.MutedUntil IS NULL OR m.MutedUntil>r.MutedUntil THEN m.MutedUntil ELSE r.MutedUntil END AS MutedUntil
FROM Recent r FULL JOIN (SELECT UserId,MutedUntil FROM Manual WHERE Seq=1 AND MutedUntil>SYSDATETIMEOFFSET()) m ON m.UserId=r.UserId;
GO
PRINT N'Khởi tạo cơ sở dữ liệu OnlineChessDB hoàn tất.';
GO
