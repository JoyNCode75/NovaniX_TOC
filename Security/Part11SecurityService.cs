using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Security.Cryptography;


namespace NovaniX_TOC.Security
{
    public enum UserRole
    {
        Operator = 0,
        Supervisor = 1,
        Administrator = 2
    }

    public sealed class UserSession
    {
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public UserRole Role { get; set; } = UserRole.Operator;
        public DateTime LoginTime { get; set; } = DateTime.Now;
    }

    public sealed class ElectronicSignatureResult
    {
        public bool IsVerified { get; set; }
        public string SignerId { get; set; } = string.Empty;
        public UserRole SignerRole { get; set; }
        public string Reason { get; set; } = string.Empty;
        public DateTime SignedAt { get; set; }
        public string SignatureHash { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public interface IPart11SecurityService
    {
        UserSession CurrentUser { get; }
        event Action<UserSession> SessionChanged;

        bool HasPermission(UserRole requiredRole);
        bool Login(string userId, string password);
        void Logout();

        Task<ElectronicSignatureResult> RequestElectronicSignatureAsync(
            string actionTitle,
            UserRole requiredRole,
            Func<string, UserRole, Task<(bool ok, string userId, string password, string reason)>> promptCallback);
    }

    public sealed class Part11SecurityService : IPart11SecurityService
    {
        private sealed class CredentialRecord
        {
            public string UserId { get; set; } = string.Empty;
            public string DisplayName { get; set; } = string.Empty;
            public UserRole Role { get; set; }
            public string PasswordHash { get; set; } = string.Empty;
        }

        private readonly Dictionary<string, CredentialRecord> _users =
            new Dictionary<string, CredentialRecord>(StringComparer.OrdinalIgnoreCase);

        private UserSession _currentUser;
        public UserSession CurrentUser
        {
            get { return _currentUser; }
            private set
            {
                _currentUser = value;
                SessionChanged?.Invoke(_currentUser);
            }
        }

        public event Action<UserSession> SessionChanged;

        public Part11SecurityService()
        {
            RegisterDefaultUsers();
            CurrentUser = new UserSession
            {
                UserId = "OP_01",
                DisplayName = "Operator 01",
                Role = UserRole.Operator,
                LoginTime = DateTime.Now
            };
        }

        private void RegisterDefaultUsers()
        {
            _users["OP_01"] = new CredentialRecord
            {
                UserId = "OP_01",
                DisplayName = "Operator 01",
                Role = UserRole.Operator,
                PasswordHash = ComputeSha256("1234")
            };

            _users["SUP_01"] = new CredentialRecord
            {
                UserId = "SUP_01",
                DisplayName = "Supervisor 01",
                Role = UserRole.Supervisor,
                PasswordHash = ComputeSha256("1234")
            };

            _users["ADM_01"] = new CredentialRecord
            {
                UserId = "ADM_01",
                DisplayName = "Administrator 01",
                Role = UserRole.Administrator,
                PasswordHash = ComputeSha256("1234")
            };
        }

        public bool HasPermission(UserRole requiredRole)
        {
            if (_currentUser == null)
                return false;

            return (int)_currentUser.Role >= (int)requiredRole;
        }

        public bool Login(string userId, string password)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrEmpty(password))
                return false;

            if (!_users.TryGetValue(userId.Trim(), out CredentialRecord record))
                return false;

            string inputHash = ComputeSha256(password);
            if (!string.Equals(record.PasswordHash, inputHash, StringComparison.OrdinalIgnoreCase))
                return false;

            CurrentUser = new UserSession
            {
                UserId = record.UserId,
                DisplayName = record.DisplayName,
                Role = record.Role,
                LoginTime = DateTime.Now
            };
            return true;
        }

        public void Logout()
        {
            CurrentUser = null;
        }

        public async Task<ElectronicSignatureResult> RequestElectronicSignatureAsync(
            string actionTitle,
            UserRole requiredRole,
            Func<string, UserRole, Task<(bool ok, string userId, string password, string reason)>> promptCallback)
        {
            if (promptCallback == null)
            {
                return new ElectronicSignatureResult
                {
                    IsVerified = false,
                    ErrorMessage = "Signature prompt callback is not configured."
                };
            }

            var (ok, userId, password, reason) = await promptCallback(actionTitle ?? string.Empty, requiredRole);
            if (!ok)
            {
                return new ElectronicSignatureResult
                {
                    IsVerified = false,
                    ErrorMessage = "Electronic signature cancelled."
                };
            }

            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrEmpty(password))
            {
                return new ElectronicSignatureResult
                {
                    IsVerified = false,
                    ErrorMessage = "User ID and password are required."
                };
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                return new ElectronicSignatureResult
                {
                    IsVerified = false,
                    ErrorMessage = "Signature reason is required."
                };
            }

            if (!_users.TryGetValue(userId.Trim(), out CredentialRecord record))
            {
                return new ElectronicSignatureResult
                {
                    IsVerified = false,
                    ErrorMessage = $"Unknown user ID: {userId}"
                };
            }

            string inputHash = ComputeSha256(password);
            if (!string.Equals(record.PasswordHash, inputHash, StringComparison.OrdinalIgnoreCase))
            {
                return new ElectronicSignatureResult
                {
                    IsVerified = false,
                    ErrorMessage = "Invalid credentials for electronic signature."
                };
            }

            if ((int)record.Role < (int)requiredRole)
            {
                return new ElectronicSignatureResult
                {
                    IsVerified = false,
                    ErrorMessage = $"Insufficient role ({record.Role}). Required: {requiredRole}."
                };
            }

            DateTime signedAt = DateTime.UtcNow;
            string payload = $"{actionTitle}|{record.UserId}|{record.Role}|{reason.Trim()}|{signedAt:O}";
            string sigHash = ComputeSha256(payload);

            return new ElectronicSignatureResult
            {
                IsVerified = true,
                SignerId = record.UserId,
                SignerRole = record.Role,
                Reason = reason.Trim(),
                SignedAt = signedAt,
                SignatureHash = sigHash
            };
        }

        private static string ComputeSha256(string plainText)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(plainText ?? string.Empty));
                StringBuilder sb = new StringBuilder(bytes.Length * 2);
                foreach (byte b in bytes)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }
    }
}