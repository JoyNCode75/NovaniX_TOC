using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using NovaniX_TOC.Models;
using NovaniX_TOC.Security;

namespace NovaniX_TOC.Services
{
    public sealed class MeasurementLogRecord
    {
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public string BatchLotNo { get; set; } = string.Empty;
        public string RecipeId { get; set; } = string.Empty;
        public string RecipeName { get; set; } = string.Empty;
        public string TargetReagent { get; set; } = string.Empty;
        public string Mode { get; set; } = "GRAB_MODE";
        public float TocValue { get; set; }
        public string TocUnit { get; set; } = "ppb";
        public float TcValue { get; set; }
        public float IcValue { get; set; }
        public double LimitPpb { get; set; }
        public bool IsPass { get; set; }
    }

    public sealed class AuditTrailDisplayItem
    {
        public long RecordId { get; set; }
        public string TimestampText { get; set; } = string.Empty;
        public string Source { get; set; } = "GENERAL";
        public string OperatorId { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public string SignerId { get; set; } = string.Empty;
        public string SignatureHashShort { get; set; } = string.Empty;
        public string ChainHashShort { get; set; } = string.Empty;
    }

    public sealed class SieversDataLogger
    {
        private readonly string _logDirectory;
        private readonly string _dbPath;
        private readonly string _csvPath;
        private readonly string _auditCsvPath;
        private readonly object _syncLock = new object();
        private bool _schemaInitialized;

        public SieversDataLogger(string baseDirectory = null)
        {
            string root = string.IsNullOrWhiteSpace(baseDirectory)
                ? AppDomain.CurrentDomain.BaseDirectory
                : baseDirectory;

            _logDirectory = Path.Combine(root, "Logs");
            Directory.CreateDirectory(_logDirectory);

            _dbPath = Path.Combine(_logDirectory, "sievers_m9_history.db");
            _csvPath = Path.Combine(_logDirectory, "sievers_m9_measurements.csv");
            _auditCsvPath = Path.Combine(_logDirectory, "sievers_m9_audit_trail.csv");
        }

        private string ConnectionString => $"Data Source={_dbPath}";

        private void EnsureInitialized()
        {
            if (_schemaInitialized)
                return;

            lock (_syncLock)
            {
                if (_schemaInitialized)
                    return;

                if (!File.Exists(_csvPath))
                {
                    File.WriteAllText(
                        _csvPath,
                        "Timestamp,BatchLotNo,RecipeId,RecipeName,TargetReagent,Mode,TocValue,TocUnit,TcValue,IcValue,LimitPpb,IsPass\r\n",
                        Encoding.UTF8);
                }

                if (!File.Exists(_auditCsvPath))
                {
                    File.WriteAllText(
                        _auditCsvPath,
                        "RecordId,TimestampUtc,Source,OperatorId,Action,Details,SignerId,SignerRole,SignatureReason,SignatureHash,PrevHash,ChainHash\r\n",
                        Encoding.UTF8);
                }

                try
                {
                    using (var conn = new SqliteConnection(ConnectionString))
                    {
                        conn.Open();
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS MeasurementHistory (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Timestamp TEXT NOT NULL,
    BatchLotNo TEXT NOT NULL,
    RecipeId TEXT NOT NULL,
    RecipeName TEXT NOT NULL,
    TargetReagent TEXT NOT NULL,
    Mode TEXT NOT NULL,
    TocValue REAL NOT NULL,
    TocUnit TEXT NOT NULL,
    TcValue REAL NOT NULL,
    IcValue REAL NOT NULL,
    LimitPpb REAL NOT NULL,
    IsPass INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS AuditTrail (
    RecordId INTEGER PRIMARY KEY AUTOINCREMENT,
    TimestampUtc TEXT NOT NULL,
    Source TEXT NOT NULL,
    OperatorId TEXT NOT NULL,
    Action TEXT NOT NULL,
    Details TEXT NOT NULL,
    SignerId TEXT NOT NULL,
    SignerRole TEXT NOT NULL,
    SignatureReason TEXT NOT NULL,
    SignatureHash TEXT NOT NULL,
    PrevHash TEXT NOT NULL,
    ChainHash TEXT NOT NULL
);";
                            cmd.ExecuteNonQuery();
                        }
                    }
                }
                catch
                {
                    // SQLite 네이티브 바이너리 미로드 환경에서도 CSV 기반 기록이 동작하도록 허용
                }

                _schemaInitialized = true;
            }
        }

        public Task AppendMeasurementAsync(MeasurementLogRecord record, CancellationToken cancellationToken = default)
        {
            if (record == null)
                throw new ArgumentNullException(nameof(record));

            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureInitialized();

                lock (_syncLock)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    AppendMeasurementCsv(record);
                    TryInsertMeasurementSqlite(record);
                }
            }, cancellationToken);
        }

        public Task LogAuditAsync(
            string operatorId,
            string action,
            string details,
            CancellationToken cancellationToken = default)
        {
            return AppendAuditInternalAsync(
                source: "GENERAL",
                operatorId: operatorId ?? "SYSTEM",
                action: action ?? string.Empty,
                details: details ?? string.Empty,
                signerId: string.Empty,
                signerRole: string.Empty,
                signatureReason: string.Empty,
                signatureHash: string.Empty,
                cancellationToken: cancellationToken);
        }

        public Task AppendSignedAuditAsync(
            string operatorId,
            string action,
            string details,
            ElectronicSignatureResult signature,
            CancellationToken cancellationToken = default)
        {
            string signerId = signature?.SignerId ?? operatorId ?? string.Empty;
            string signerRole = signature != null ? signature.SignerRole.ToString() : string.Empty;
            string reason = signature?.Reason ?? string.Empty;
            string sigHash = signature?.SignatureHash ?? string.Empty;

            return AppendAuditInternalAsync(
                source: "PART11_SIGNED",
                operatorId: operatorId ?? signerId,
                action: action ?? string.Empty,
                details: details ?? string.Empty,
                signerId: signerId,
                signerRole: signerRole,
                signatureReason: reason,
                signatureHash: sigHash,
                cancellationToken: cancellationToken);
        }

        private Task AppendAuditInternalAsync(
            string source,
            string operatorId,
            string action,
            string details,
            string signerId,
            string signerRole,
            string signatureReason,
            string signatureHash,
            CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureInitialized();

                lock (_syncLock)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    long nextId = GetNextAuditId();
                    string tsUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                    string prevHash = GetLastChainHash();
                    string canonical = string.Join(
                        "|",
                        nextId.ToString(CultureInfo.InvariantCulture),
                        tsUtc,
                        source,
                        operatorId,
                        action,
                        details,
                        signerId,
                        signerRole,
                        signatureReason,
                        signatureHash,
                        prevHash);
                    string chainHash = ComputeSha256(canonical);

                    AppendAuditCsv(
                        nextId,
                        tsUtc,
                        source,
                        operatorId,
                        action,
                        details,
                        signerId,
                        signerRole,
                        signatureReason,
                        signatureHash,
                        prevHash,
                        chainHash);

                    TryInsertAuditSqlite(
                        nextId,
                        tsUtc,
                        source,
                        operatorId,
                        action,
                        details,
                        signerId,
                        signerRole,
                        signatureReason,
                        signatureHash,
                        prevHash,
                        chainHash);
                }
            }, cancellationToken);
        }

        public Task<List<AuditTrailDisplayItem>> GetRecentAuditEntriesAsync(int maxCount = 300)
        {
            return Task.Run(() =>
            {
                EnsureInitialized();
                var result = new List<AuditTrailDisplayItem>();

                lock (_syncLock)
                {
                    if (!File.Exists(_auditCsvPath))
                        return result;

                    string[] lines = File.ReadAllLines(_auditCsvPath, Encoding.UTF8);
                    for (int i = lines.Length - 1; i >= 1 && result.Count < maxCount; i--)
                    {
                        if (string.IsNullOrWhiteSpace(lines[i]))
                            continue;

                        string[] cols = ParseCsvLine(lines[i]);
                        if (cols.Length < 12)
                            continue;

                        long.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long recId);
                        DateTime localTime = DateTime.MinValue;
                        if (DateTime.TryParse(cols[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsedUtc))
                        {
                            localTime = parsedUtc.ToLocalTime();
                        }

                        string sigHash = cols[9] ?? string.Empty;
                        string chainHash = cols[11] ?? string.Empty;

                        result.Add(new AuditTrailDisplayItem
                        {
                            RecordId = recId,
                            TimestampText = localTime == DateTime.MinValue
                                ? cols[1]
                                : localTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                            Source = cols[2],
                            OperatorId = cols[3],
                            Action = cols[4],
                            Details = cols[5],
                            SignerId = cols[6],
                            SignatureHashShort = sigHash.Length > 10 ? sigHash.Substring(0, 10) : sigHash,
                            ChainHashShort = chainHash.Length > 10 ? chainHash.Substring(0, 10) : chainHash
                        });
                    }
                }

                return result;
            });
        }

        public Task<(bool IsValid, long TamperedRecordId)> VerifyIntegrityAsync()
        {
            return Task.Run(() =>
            {
                EnsureInitialized();

                lock (_syncLock)
                {
                    if (!File.Exists(_auditCsvPath))
                        return (true, 0L);

                    string[] lines = File.ReadAllLines(_auditCsvPath, Encoding.UTF8);
                    string expectedPrevHash = "GENESIS";

                    for (int i = 1; i < lines.Length; i++)
                    {
                        if (string.IsNullOrWhiteSpace(lines[i]))
                            continue;

                        string[] cols = ParseCsvLine(lines[i]);
                        if (cols.Length < 12)
                        {
                            long.TryParse(cols.Length > 0 ? cols[0] : i.ToString(), out long badId);
                            return (false, badId);
                        }

                        long.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long recId);
                        string tsUtc = cols[1];
                        string source = cols[2];
                        string opId = cols[3];
                        string action = cols[4];
                        string details = cols[5];
                        string signerId = cols[6];
                        string signerRole = cols[7];
                        string reason = cols[8];
                        string sigHash = cols[9];
                        string prevHash = cols[10];
                        string chainHash = cols[11];

                        if (!string.Equals(prevHash, expectedPrevHash, StringComparison.OrdinalIgnoreCase))
                        {
                            return (false, recId);
                        }

                        string canonical = string.Join(
                            "|",
                            recId.ToString(CultureInfo.InvariantCulture),
                            tsUtc,
                            source,
                            opId,
                            action,
                            details,
                            signerId,
                            signerRole,
                            reason,
                            sigHash,
                            prevHash);

                        string expectedChainHash = ComputeSha256(canonical);
                        if (!string.Equals(chainHash, expectedChainHash, StringComparison.OrdinalIgnoreCase))
                        {
                            return (false, recId);
                        }

                        expectedPrevHash = chainHash;
                    }

                    return (true, 0L);
                }
            });
        }

        private void AppendMeasurementCsv(MeasurementLogRecord record)
        {
            string line = string.Join(
                ",",
                EscapeCsv(record.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)),
                EscapeCsv(record.BatchLotNo),
                EscapeCsv(record.RecipeId),
                EscapeCsv(record.RecipeName),
                EscapeCsv(record.TargetReagent),
                EscapeCsv(record.Mode),
                record.TocValue.ToString("F4", CultureInfo.InvariantCulture),
                EscapeCsv(record.TocUnit),
                record.TcValue.ToString("F4", CultureInfo.InvariantCulture),
                record.IcValue.ToString("F4", CultureInfo.InvariantCulture),
                record.LimitPpb.ToString("F4", CultureInfo.InvariantCulture),
                record.IsPass ? "1" : "0") + "\r\n";

            File.AppendAllText(_csvPath, line, Encoding.UTF8);
        }

        private void TryInsertMeasurementSqlite(MeasurementLogRecord record)
        {
            try
            {
                using (var conn = new SqliteConnection(ConnectionString))
                {
                    conn.Open();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"
INSERT INTO MeasurementHistory
(Timestamp, BatchLotNo, RecipeId, RecipeName, TargetReagent, Mode, TocValue, TocUnit, TcValue, IcValue, LimitPpb, IsPass)
VALUES
($ts, $lot, $rid, $rname, $reagent, $mode, $toc, $tunit, $tc, $ic, $limit, $pass);";
                        cmd.Parameters.AddWithValue("$ts", record.Timestamp.ToString("O", CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("$lot", record.BatchLotNo ?? string.Empty);
                        cmd.Parameters.AddWithValue("$rid", record.RecipeId ?? string.Empty);
                        cmd.Parameters.AddWithValue("$rname", record.RecipeName ?? string.Empty);
                        cmd.Parameters.AddWithValue("$reagent", record.TargetReagent ?? string.Empty);
                        cmd.Parameters.AddWithValue("$mode", record.Mode ?? string.Empty);
                        cmd.Parameters.AddWithValue("$toc", record.TocValue);
                        cmd.Parameters.AddWithValue("$tunit", record.TocUnit ?? "ppb");
                        cmd.Parameters.AddWithValue("$tc", record.TcValue);
                        cmd.Parameters.AddWithValue("$ic", record.IcValue);
                        cmd.Parameters.AddWithValue("$limit", record.LimitPpb);
                        cmd.Parameters.AddWithValue("$pass", record.IsPass ? 1 : 0);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            catch
            {
                // CSV fallback 이미 완료됨
            }
        }

        private long GetNextAuditId()
        {
            if (!File.Exists(_auditCsvPath))
                return 1L;

            string[] lines = File.ReadAllLines(_auditCsvPath, Encoding.UTF8);
            for (int i = lines.Length - 1; i >= 1; i--)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;

                string[] cols = ParseCsvLine(lines[i]);
                if (cols.Length > 0 && long.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long lastId))
                {
                    return lastId + 1L;
                }
            }

            return 1L;
        }

        private string GetLastChainHash()
        {
            if (!File.Exists(_auditCsvPath))
                return "GENESIS";

            string[] lines = File.ReadAllLines(_auditCsvPath, Encoding.UTF8);
            for (int i = lines.Length - 1; i >= 1; i--)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;

                string[] cols = ParseCsvLine(lines[i]);
                if (cols.Length >= 12 && !string.IsNullOrWhiteSpace(cols[11]))
                {
                    return cols[11];
                }
            }

            return "GENESIS";
        }

        private void AppendAuditCsv(
            long recordId,
            string tsUtc,
            string source,
            string operatorId,
            string action,
            string details,
            string signerId,
            string signerRole,
            string reason,
            string sigHash,
            string prevHash,
            string chainHash)
        {
            string line = string.Join(
                ",",
                recordId.ToString(CultureInfo.InvariantCulture),
                EscapeCsv(tsUtc),
                EscapeCsv(source),
                EscapeCsv(operatorId),
                EscapeCsv(action),
                EscapeCsv(details),
                EscapeCsv(signerId),
                EscapeCsv(signerRole),
                EscapeCsv(reason),
                EscapeCsv(sigHash),
                EscapeCsv(prevHash),
                EscapeCsv(chainHash)) + "\r\n";

            File.AppendAllText(_auditCsvPath, line, Encoding.UTF8);
        }

        private void TryInsertAuditSqlite(
            long recordId,
            string tsUtc,
            string source,
            string operatorId,
            string action,
            string details,
            string signerId,
            string signerRole,
            string reason,
            string sigHash,
            string prevHash,
            string chainHash)
        {
            try
            {
                using (var conn = new SqliteConnection(ConnectionString))
                {
                    conn.Open();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"
INSERT INTO AuditTrail
(RecordId, TimestampUtc, Source, OperatorId, Action, Details, SignerId, SignerRole, SignatureReason, SignatureHash, PrevHash, ChainHash)
VALUES
($id, $ts, $src, $op, $act, $det, $sid, $srole, $reas, $shash, $phash, $chash);";
                        cmd.Parameters.AddWithValue("$id", recordId);
                        cmd.Parameters.AddWithValue("$ts", tsUtc);
                        cmd.Parameters.AddWithValue("$src", source);
                        cmd.Parameters.AddWithValue("$op", operatorId);
                        cmd.Parameters.AddWithValue("$act", action);
                        cmd.Parameters.AddWithValue("$det", details);
                        cmd.Parameters.AddWithValue("$sid", signerId);
                        cmd.Parameters.AddWithValue("$srole", signerRole);
                        cmd.Parameters.AddWithValue("$reas", reason);
                        cmd.Parameters.AddWithValue("$shash", sigHash);
                        cmd.Parameters.AddWithValue("$phash", prevHash);
                        cmd.Parameters.AddWithValue("$chash", chainHash);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            catch
            {
                // CSV 체인 로그 이미 완료됨
            }
        }

        private static string EscapeCsv(string input)
        {
            string val = input ?? string.Empty;
            if (val.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            {
                return "\"" + val.Replace("\"", "\"\"") + "\"";
            }
            return val;
        }

        private static string[] ParseCsvLine(string line)
        {
            var fields = new List<string>();
            if (line == null)
                return fields.ToArray();

            var sb = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            sb.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        sb.Append(ch);
                    }
                }
                else
                {
                    if (ch == '"')
                    {
                        inQuotes = true;
                    }
                    else if (ch == ',')
                    {
                        fields.Add(sb.ToString());
                        sb.Clear();
                    }
                    else
                    {
                        sb.Append(ch);
                    }
                }
            }

            fields.Add(sb.ToString());
            return fields.ToArray();
        }

        private static string ComputeSha256(string plainText)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(plainText ?? string.Empty));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (byte b in bytes)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }
    }
}