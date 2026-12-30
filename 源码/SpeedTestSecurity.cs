using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace PeripheralBattery
{
    /// <summary>
    /// 掌外测速安全层（纯 .NET Framework 实现，无第三方库）：
    ///   · 本机配置/缓存 AES-256-CBC 加密 + HMAC-SHA256 完整性校验（Encrypt-then-MAC），密钥由 DPAPI(CurrentUser) 保护；
    ///   · 控制接口请求附加时间戳、随机 Nonce 与 HMAC-SHA256 签名（控制通道强制 HTTPS + TLS 1.2+ 证书校验）；
    ///   · 会话标识使用加密安全随机数生成；节点 Host 必须是公网 IP，阻断缓存投毒/任意地址重定向。
    /// </summary>
    public static class SpeedTestSecurity
    {
        private const string Magic = "ZWENC1:";
        private static readonly object Gate = new object();
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ZhangwaiHub.CaictSpeedTest.v1");
        private static byte[] _master;
        private static byte[] _encKey;
        private static byte[] _macKey;
        private static byte[] _signKey;

        public static bool LastTamperDetected;

        private static string DataPath(string fileName)
        {
            try { return Path.Combine(AppPaths.DataDir, fileName); }
            catch { return Path.Combine(Path.GetTempPath(), fileName); }
        }

        private static byte[] Derive(byte[] key, string label)
        {
            using (HMACSHA256 h = new HMACSHA256(key))
                return h.ComputeHash(Encoding.UTF8.GetBytes(label));
        }

        private static void EnsureKeys()
        {
            lock (Gate)
            {
                if (_master != null) return;
                string keyPath = DataPath("caict-sec.key");
                byte[] key = null;
                try
                {
                    if (File.Exists(keyPath))
                    {
                        string b64 = File.ReadAllText(keyPath, Encoding.UTF8).Trim();
                        byte[] prot = Convert.FromBase64String(b64);
                        key = ProtectedData.Unprotect(prot, Entropy, DataProtectionScope.CurrentUser);
                    }
                }
                catch { key = null; }
                if (key == null || key.Length != 32)
                {
                    key = new byte[32];
                    try
                    {
                        using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(key);
                    }
                    catch
                    {
                        using (SHA256 sha = SHA256.Create())
                            key = sha.ComputeHash(Encoding.UTF8.GetBytes(Environment.MachineName + "|" + Environment.UserName + "|" + Guid.NewGuid().ToString("N")));
                    }
                    try
                    {
                        string dir = Path.GetDirectoryName(keyPath);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        byte[] prot = ProtectedData.Protect(key, Entropy, DataProtectionScope.CurrentUser);
                        File.WriteAllText(keyPath, Convert.ToBase64String(prot), new UTF8Encoding(false));
                    }
                    catch { }
                }
                _master = key;
                _encKey = Derive(key, "zw-caict-enc-aes256");
                _macKey = Derive(key, "zw-caict-mac-sha256");
                _signKey = Derive(key, "zw-caict-request-hmac");
            }
        }

        private static bool FixedEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        public static bool IsEncryptedText(string text)
        {
            return text != null && text.StartsWith(Magic, StringComparison.Ordinal);
        }

        public static string EncryptText(string plain)
        {
            if (plain == null) plain = "";
            EnsureKeys();
            byte[] iv = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(iv);
            byte[] plainBytes = Encoding.UTF8.GetBytes(plain);
            byte[] cipher;
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = _encKey;
                aes.IV = iv;
                using (ICryptoTransform enc = aes.CreateEncryptor())
                    cipher = enc.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
            }
            byte[] macInput = new byte[iv.Length + cipher.Length];
            Buffer.BlockCopy(iv, 0, macInput, 0, iv.Length);
            Buffer.BlockCopy(cipher, 0, macInput, iv.Length, cipher.Length);
            byte[] mac;
            using (HMACSHA256 h = new HMACSHA256(_macKey)) mac = h.ComputeHash(macInput);
            byte[] all = new byte[iv.Length + cipher.Length + mac.Length];
            Buffer.BlockCopy(iv, 0, all, 0, iv.Length);
            Buffer.BlockCopy(cipher, 0, all, iv.Length, cipher.Length);
            Buffer.BlockCopy(mac, 0, all, iv.Length + cipher.Length, mac.Length);
            return Magic + Convert.ToBase64String(all);
        }

        public static string DecryptText(string text)
        {
            if (text == null) return null;
            text = text.Trim();
            if (!text.StartsWith(Magic, StringComparison.Ordinal)) return null;
            try
            {
                byte[] all = Convert.FromBase64String(text.Substring(Magic.Length));
                if (all.Length < 16 + 16 + 32) { LastTamperDetected = true; return null; }
                int cipherLen = all.Length - 16 - 32;
                byte[] iv = new byte[16];
                byte[] cipher = new byte[cipherLen];
                byte[] mac = new byte[32];
                Buffer.BlockCopy(all, 0, iv, 0, 16);
                Buffer.BlockCopy(all, 16, cipher, 0, cipherLen);
                Buffer.BlockCopy(all, 16 + cipherLen, mac, 0, 32);
                byte[] macInput = new byte[16 + cipherLen];
                Buffer.BlockCopy(iv, 0, macInput, 0, 16);
                Buffer.BlockCopy(cipher, 0, macInput, 16, cipherLen);
                EnsureKeys();
                byte[] expect;
                using (HMACSHA256 h = new HMACSHA256(_macKey)) expect = h.ComputeHash(macInput);
                if (!FixedEquals(expect, mac)) { LastTamperDetected = true; return null; }
                using (Aes aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = _encKey;
                    aes.IV = iv;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                    {
                        byte[] plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
                        return Encoding.UTF8.GetString(plain);
                    }
                }
            }
            catch
            {
                LastTamperDetected = true;
                return null;
            }
        }

        public static string ReadFile(string path, bool allowLegacyPlain)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (IsEncryptedText(raw)) return DecryptText(raw);
                if (allowLegacyPlain) return raw;
                LastTamperDetected = true;
                return null;
            }
            catch { return null; }
        }

        public static bool WriteFile(string path, string plain)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, EncryptText(plain ?? ""), new UTF8Encoding(false));
                return true;
            }
            catch { return false; }
        }

        public static string NewNonce()
        {
            byte[] b = new byte[16];
            try { using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b); }
            catch { Guid.NewGuid().ToByteArray().CopyTo(b, 0); }
            return Hex(b);
        }

        public static string NewPseudoImei()
        {
            byte[] b = new byte[8];
            try { using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b); }
            catch
            {
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("N") + DateTime.UtcNow.Ticks));
                    Buffer.BlockCopy(h, 0, b, 0, 8);
                }
            }
            return "TS" + Hex(b).ToUpperInvariant();
        }

        public static string SignRequest(string method, string pathAndQuery, string imei, long timestamp, string nonce)
        {
            EnsureKeys();
            string canonical = (method ?? "GET").ToUpperInvariant() + "\n"
                + (pathAndQuery ?? "/") + "\n"
                + (imei ?? "") + "\n"
                + timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n"
                + (nonce ?? "");
            using (HMACSHA256 h = new HMACSHA256(_signKey))
                return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(canonical)));
        }

        private static string Hex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            for (int i = 0; i < b.Length; i++) sb.Append(b[i].ToString("x2"));
            return sb.ToString();
        }

        /// <summary>节点地址只允许公网单播 IP + 合法端口，防止被篡改的缓存把测速流量导向任意主机。</summary>
        public static bool IsValidPublicNodeHost(string host, int port)
        {
            if (string.IsNullOrEmpty(host) || port <= 0 || port > 65535) return false;
            host = host.Trim();
            if (host.StartsWith("[", StringComparison.Ordinal) && host.EndsWith("]", StringComparison.Ordinal))
                host = host.Substring(1, host.Length - 2);
            IPAddress ip;
            if (!IPAddress.TryParse(host, out ip)) return false;
            byte[] b = ip.GetAddressBytes();
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.Broadcast) || IPAddress.IsLoopback(ip)) return false;
                int a0 = b[0], a1 = b[1], a2 = b[2];
                if (a0 == 0 || a0 == 10 || a0 == 127) return false;
                if (a0 == 169 && a1 == 254) return false;
                if (a0 == 172 && a1 >= 16 && a1 <= 31) return false;
                if (a0 == 192 && a1 == 168) return false;
                if (a0 == 100 && a1 >= 64 && a1 <= 127) return false;
                if (a0 == 192 && a1 == 0 && a2 == 2) return false;
                if (a0 == 198 && (a1 == 18 || a1 == 19)) return false;
                if (a0 >= 224) return false;
                return true;
            }
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                if (ip.Equals(IPAddress.IPv6Any) || IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast) return false;
                if ((b[0] & 0xFE) == 0xFC) return false; // fc00::/7 ULA
                return true;
            }
            return false;
        }
    }
}
