using System.Security.Cryptography;
using System.Text;

namespace DahuaMachineDocking.WebApi.Services.Auth
{
    /// <summary>
    /// 秘密值的哈希与随机生成。
    ///
    /// <para>
    /// <c>client_secret</c> 用 PBKDF2-SHA256（随机盐 + 固定时间比较）；
    /// AccessToken 本身是 32 字节随机数，直接用 SHA-256 即可（可按键值查库）。
    /// 两者都<b>不存明文</b>。
    /// </para>
    /// </summary>
    public static class ApiSecretHasher
    {
        /// <summary>PBKDF2 迭代次数。</summary>
        public const int Iterations = 100_000;

        private const string Algorithm = "pbkdf2-sha256";
        private const int SaltBytes = 16;
        private const int HashBytes = 32;

        /// <summary>生成随机 client_secret（32 字节 Base64Url，43 字符）。</summary>
        public static string GenerateSecret() => Base64Url(RandomNumberGenerator.GetBytes(32));

        /// <summary>生成随机 AccessToken（32 字节 Base64Url，43 字符）。</summary>
        public static string GenerateToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

        /// <summary>生成随机 client_id。</summary>
        public static string GenerateClientId() => "client-" + Base64Url(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

        /// <summary>计算 client_secret 的 PBKDF2 哈希（<c>pbkdf2-sha256$迭代$盐$哈希</c>）。</summary>
        public static string HashSecret(string secret)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltBytes);
            var hash = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(secret ?? string.Empty),
                salt,
                Iterations,
                HashAlgorithmName.SHA256,
                HashBytes);

            return $"{Algorithm}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
        }

        /// <summary>校验 client_secret（固定时间比较，防时序侧信道）。</summary>
        public static bool VerifySecret(string? secret, string? storedHash)
        {
            if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(storedHash))
            {
                return false;
            }

            var parts = storedHash.Split('$');
            if (parts.Length != 4 || !string.Equals(parts[0], Algorithm, StringComparison.Ordinal))
            {
                return false;
            }

            if (!int.TryParse(parts[1], out var iterations) || iterations <= 0)
            {
                return false;
            }

            byte[] salt;
            byte[] expected;

            try
            {
                salt = Convert.FromBase64String(parts[2]);
                expected = Convert.FromBase64String(parts[3]);
            }
            catch (FormatException)
            {
                return false;
            }

            var actual = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(secret),
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expected.Length);

            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }

        /// <summary>计算 token 的 SHA-256（十六进制小写）。</summary>
        public static string HashToken(string token)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token ?? string.Empty));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private static string Base64Url(byte[] bytes)
            => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
