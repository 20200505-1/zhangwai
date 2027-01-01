using System;
using System.Collections.Generic;
using System.Text;

namespace PeripheralBattery
{
    public sealed class GitHubDownloadCandidate
    {
        public string Url = "";
        public string Label = "";
        public string Host = "";
        public bool IsMirror;
        public bool IsGitHub;
    }

    /// <summary>
    /// GitHub 国内加速下载线路。参考 LxMine 更新器的镜像与回退策略：
    /// gh-proxy.org、ghfast.top 依次尝试，保留掌外原有的 gh-proxy.com，最后回退 GitHub 官方直连。
    /// 加速镜像仅作为传输通道，不内置其代码；文件是否可信仍由调用方按 SHA-256 与格式校验决定。
    /// </summary>
    public static class GitHubDownloadMirror
    {
        private sealed class MirrorDef
        {
            public string Prefix;
            public string Label;
            public MirrorDef(string prefix, string label) { Prefix = prefix; Label = label; }
        }

        private static readonly MirrorDef[] Mirrors = new MirrorDef[]
        {
            new MirrorDef("https://gh-proxy.org/", "GH-Proxy 国内加速"),
            new MirrorDef("https://ghfast.top/", "GHFast 国内加速"),
            new MirrorDef("https://gh-proxy.com/", "GH-Proxy.com 国内加速"),
        };

        /// <summary>
        /// 为下载地址生成候选线路：GitHub 地址返回「国内镜像 → GitHub 直连」，其他地址原样返回单条直连。
        /// 已带镜像前缀的地址不会重复套娃。
        /// </summary>
        public static List<GitHubDownloadCandidate> Expand(string url)
        {
            List<GitHubDownloadCandidate> result = new List<GitHubDownloadCandidate>();
            string raw = (url ?? "").Trim();
            if (raw.Length == 0) return result;

            Uri uri;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                result.Add(new GitHubDownloadCandidate { Url = raw, Label = "直连", Host = HostOf(raw) });
                return result;
            }

            if (IsAlreadyMirrorUrl(uri))
            {
                result.Add(new GitHubDownloadCandidate { Url = raw, Label = "GitHub 国内加速", Host = uri.Host, IsMirror = true, IsGitHub = true });
                return result;
            }

            bool github = IsAccelerableGitHubUri(uri);
            if (github)
            {
                for (int i = 0; i < Mirrors.Length; i++)
                {
                    MirrorDef m = Mirrors[i];
                    result.Add(new GitHubDownloadCandidate
                    {
                        Url = m.Prefix + raw,
                        Label = m.Label,
                        Host = HostOf(m.Prefix),
                        IsMirror = true,
                        IsGitHub = true
                    });
                }
            }
            result.Add(new GitHubDownloadCandidate
            {
                Url = raw,
                Label = github ? "GitHub 直连" : HostOf(raw),
                Host = uri.Host,
                IsMirror = false,
                IsGitHub = github
            });
            return result;
        }

        public static bool IsGitHubUrl(string url)
        {
            Uri uri;
            return TryParseAbsolute(url, out uri) && IsGitHubHost(uri.Host);
        }

        public static string HostOf(string url)
        {
            Uri uri;
            if (TryParseAbsolute(url, out uri)) return uri.Host;
            return "?";
        }

        /// <summary>把 GitHub Release 资源摘要（如 sha256:abcd...）规范化为 64 位小写十六进制；无效时返回空串。</summary>
        public static string NormalizeSha256(string value)
        {
            string s = (value ?? "").Trim().ToLowerInvariant();
            if (s.StartsWith("sha256:", StringComparison.Ordinal)) s = s.Substring(7);
            if (s.Length != 64) return "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!hex) return "";
            }
            return s;
        }

        /// <summary>识别加速镜像或下载地址返回的 HTML / JSON 错误页，避免把错误页当成二进制包写入磁盘。</summary>
        public static bool LooksLikeErrorPage(byte[] data)
        {
            if (data == null || data.Length == 0) return true;
            int len = Math.Min(data.Length, 64);
            string head = Encoding.ASCII.GetString(data, 0, len).TrimStart().ToLowerInvariant();
            return head.StartsWith("<!doctype", StringComparison.Ordinal)
                || head.StartsWith("<html", StringComparison.Ordinal)
                || head.StartsWith("<?xml", StringComparison.Ordinal)
                || head.StartsWith("{", StringComparison.Ordinal);
        }

        private static bool TryParseAbsolute(string url, out Uri uri)
        {
            uri = null;
            string raw = (url ?? "").Trim();
            if (raw.Length == 0) return false;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out uri)) return false;
            return uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp;
        }

        private static bool IsGitHubHost(string host)
        {
            return string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "www.github.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAccelerableGitHubUri(Uri uri)
        {
            if (uri == null || uri.Scheme != Uri.UriSchemeHttps) return false;
            if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;
            if (!IsGitHubHost(uri.Host)) return false;
            if (uri.AbsolutePath.Length <= 1) return false;
            return true;
        }

        private static bool IsAlreadyMirrorUrl(Uri uri)
        {
            if (uri == null) return false;
            string raw = uri.AbsoluteUri;
            for (int i = 0; i < Mirrors.Length; i++)
            {
                if (raw.StartsWith(Mirrors[i].Prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
            for (int i = 0; i < Mirrors.Length; i++)
            {
                Uri mu;
                if (Uri.TryCreate(Mirrors[i].Prefix, UriKind.Absolute, out mu)
                    && string.Equals(uri.Host, mu.Host, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
