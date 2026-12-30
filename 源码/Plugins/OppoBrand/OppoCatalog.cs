using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PeripheralBattery
{
    /// <summary>型号资料条目（数据来自 OppoPodsManager 的官方型号表，GPL-3.0）。</summary>
    internal sealed class OppoModel
    {
        public string Name = "";
        public string Brand = "";
        public string ProductId = "";
        public string Series = "";
        public string Uuid = "";
        public string Source = "";
        public bool Spp;
        public string[] Features = new string[0];

        public string FeatureSummary
        {
            get
            {
                if (Features == null || Features.Length == 0) return "型号表未声明进阶能力";
                return string.Join(" · ", Features);
            }
        }

        public string SourceLabel
        {
            get { return Source == "vivo" ? "vivo / iQOO 官方型号表" : "OPPO Pods 官方型号表"; }
        }
    }

    /// <summary>
    /// oppo-brand 插件内置型号库：合并 OPPO / OnePlus / realme（135 款）与 vivo / iQOO（43 款）
    /// 共 178 款独立型号；只做型号资料、能力声明与本地匹配，不发送耳机控制命令。
    /// </summary>
    internal static class OppoCatalog
    {
        private static readonly List<OppoModel> _models = Load();
        private static readonly Dictionary<string, OppoModel> _byNorm = new Dictionary<string, OppoModel>(StringComparer.Ordinal);
        private static readonly Dictionary<string, OppoModel> _byStripped = new Dictionary<string, OppoModel>(StringComparer.Ordinal);
        private static readonly Dictionary<string, OppoModel> _byName = new Dictionary<string, OppoModel>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _normOf = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> _strippedOf = new Dictionary<string, string>(StringComparer.Ordinal);

        static OppoCatalog()
        {
            for (int i = 0; i < _models.Count; i++)
            {
                OppoModel m = _models[i];
                if (m == null || string.IsNullOrEmpty(m.Name)) continue;
                _byName[m.Name] = m;
                string n = NormalizeName(m.Name);
                string s = StripBrand(n);
                _normOf[m.Name] = n;
                _strippedOf[m.Name] = s;
                if (n.Length > 0) _byNorm[n] = m;
                if (s.Length > 0 && !_byStripped.ContainsKey(s)) _byStripped[s] = m;
                else if (s.Length > 0 && _byStripped[s] != m) _byStripped[s] = null;
            }
        }

        public static List<OppoModel> All { get { return new List<OppoModel>(_models); } }
        public static int TotalCount { get { return _models.Count; } }

        public static int OplusCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _models.Count; i++) if (_models[i].Source != "vivo") n++;
                return n;
            }
        }

        public static int VivoCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _models.Count; i++) if (_models[i].Source == "vivo") n++;
                return n;
            }
        }

        private static List<OppoModel> Load()
        {
            Dictionary<string, OppoModel> merged = new Dictionary<string, OppoModel>(StringComparer.OrdinalIgnoreCase);
            List<OppoModel> list = new List<OppoModel>();
            string raw = OppoCatalogData.Raw ?? "";
            string[] lines = raw.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                // 注意不要 Trim() 掉行尾 Tab：无进阶能力声明的型号最后一段为空字段。
                string line = (lines[i] ?? "").TrimEnd('\r', '\n', ' ');
                if (line.Length == 0) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 7) continue;
                string source = (parts[0] ?? "").Trim();
                string brand = (parts[1] ?? "").Trim();
                string name = (parts[2] ?? "").Trim();
                string productId = (parts[3] ?? "").Trim();
                string series = (parts[4] ?? "").Trim();
                bool spp = (parts[5] ?? "").Trim() == "1";
                string uuid = (parts[6] ?? "").Trim();
                string featureText = parts.Length > 7 ? (parts[7] ?? "") : "";
                string[] features = featureText.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                if (name.Length == 0) continue;

                OppoModel existing;
                if (merged.TryGetValue(name, out existing))
                {
                    // 官方型号表里同名配置（如 OnePlus Buds 的两个硬件 ID）合并为一个型号。
                    existing.ProductId = MergeIds(existing.ProductId, productId);
                    existing.Spp = existing.Spp || spp;
                    if (string.IsNullOrEmpty(existing.Uuid)) existing.Uuid = uuid;
                    existing.Features = MergeFeatures(existing.Features, features);
                    continue;
                }

                OppoModel m = new OppoModel();
                m.Name = name;
                m.Brand = brand;
                m.ProductId = productId;
                m.Series = series;
                m.Spp = spp;
                m.Uuid = uuid;
                m.Source = source;
                m.Features = MergeFeatures(new string[0], features);
                merged[name] = m;
                list.Add(m);
            }
            list.Sort(CompareModels);
            return list;
        }

        private static string MergeIds(string a, string b)
        {
            List<string> ids = new List<string>();
            AddIds(ids, a);
            AddIds(ids, b);
            return string.Join(" / ", ids.ToArray());
        }

        private static void AddIds(List<string> ids, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] parts = text.Split(new char[] { '/', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim();
                if (id.Length > 0 && !ids.Contains(id)) ids.Add(id);
            }
        }

        private static string[] MergeFeatures(string[] a, string[] b)
        {
            List<string> list = new List<string>();
            if (a != null) for (int i = 0; i < a.Length; i++) if (!string.IsNullOrEmpty(a[i]) && !list.Contains(a[i])) list.Add(a[i]);
            if (b != null) for (int i = 0; i < b.Length; i++) if (!string.IsNullOrEmpty(b[i]) && !list.Contains(b[i])) list.Add(b[i]);
            return list.ToArray();
        }

        private static int CompareModels(OppoModel x, OppoModel y)
        {
            if (x == null || y == null) return 0;
            int sx = x.Source == "vivo" ? 1 : 0;
            int sy = y.Source == "vivo" ? 1 : 0;
            if (sx != sy) return sx.CompareTo(sy);
            int bx = BrandOrder(x.Brand);
            int by = BrandOrder(y.Brand);
            if (bx != by) return bx.CompareTo(by);
            return string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
        }

        private static int BrandOrder(string brand)
        {
            if (string.Equals(brand, "OPPO", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(brand, "OnePlus", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(brand, "realme", StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(brand, "vivo", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(brand, "iQOO", StringComparison.OrdinalIgnoreCase)) return 4;
            return 9;
        }

        public static string NormalizeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string form = s;
            try { form = s.Normalize(NormalizationForm.FormKC); } catch { }
            StringBuilder sb = new StringBuilder(form.Length);
            for (int i = 0; i < form.Length; i++)
            {
                char c = form[i];
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private static string StripBrand(string norm)
        {
            if (string.IsNullOrEmpty(norm)) return "";
            string[] brands = new string[] { "oppo", "oneplus", "realme", "vivo", "iqoo", "dizo" };
            for (int i = 0; i < brands.Length; i++)
            {
                string b = brands[i];
                if (norm.Length > b.Length && norm.StartsWith(b, StringComparison.Ordinal))
                    return norm.Substring(b.Length);
            }
            return norm;
        }

        private static bool HasBrandToken(string deviceName)
        {
            string s = (deviceName ?? "").ToLowerInvariant();
            return s.IndexOf("oppo", StringComparison.Ordinal) >= 0
                || s.IndexOf("oneplus", StringComparison.Ordinal) >= 0
                || s.IndexOf("realme", StringComparison.Ordinal) >= 0
                || s.IndexOf("enco", StringComparison.Ordinal) >= 0
                || s.IndexOf("vivo", StringComparison.Ordinal) >= 0
                || s.IndexOf("iqoo", StringComparison.Ordinal) >= 0
                || s.IndexOf("dizo", StringComparison.Ordinal) >= 0;
        }

        private static bool IsVivoBrand(string brand)
        {
            return string.Equals(brand, "vivo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(brand, "iQOO", StringComparison.OrdinalIgnoreCase);
        }

        public static bool LooksLikeBrand(string deviceName)
        {
            // 只按明确的品牌/产品线标记识别，禁止用型号模糊匹配兜底，否则
            // “HUAWEI FreeBuds Pro 2” 会因为包含 “Buds Pro 2” 被误判为 OnePlus 设备。
            return HasBrandToken(deviceName);
        }

        public static OppoModel FindByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            OppoModel m;
            if (_byName.TryGetValue(name.Trim(), out m)) return m;
            return null;
        }

        /// <summary>按 Windows 蓝牙设备名匹配型号，支持品牌前缀省略、括号/空格差异与常见蓝牙后缀。</summary>
        public static OppoModel Match(string deviceName)
        {
            if (!HasBrandToken(deviceName)) return null;
            string norm = NormalizeName(deviceName);
            if (norm.Length < 3) return null;

            string raw = (deviceName ?? "").ToLowerInvariant();
            bool hasVivo = raw.IndexOf("vivo", StringComparison.Ordinal) >= 0 || raw.IndexOf("iqoo", StringComparison.Ordinal) >= 0;
            bool hasOplus = raw.IndexOf("oppo", StringComparison.Ordinal) >= 0 || raw.IndexOf("oneplus", StringComparison.Ordinal) >= 0
                || raw.IndexOf("realme", StringComparison.Ordinal) >= 0 || raw.IndexOf("enco", StringComparison.Ordinal) >= 0
                || raw.IndexOf("dizo", StringComparison.Ordinal) >= 0;

            OppoModel m;
            if (_byNorm.TryGetValue(norm, out m) && m != null) return m;

            string stripped = StripBrand(norm);
            if (stripped.Length >= 3 && _byStripped.TryGetValue(stripped, out m) && m != null) return m;

            OppoModel best = null;
            int bestLen = 0;
            bool tie = false;
            for (int i = 0; i < _models.Count; i++)
            {
                OppoModel cand = _models[i];
                if (hasVivo && !hasOplus && !IsVivoBrand(cand.Brand)) continue;
                if (hasOplus && !hasVivo && IsVivoBrand(cand.Brand)) continue;
                string mn = _normOf[cand.Name];
                string ms = _strippedOf[cand.Name];
                int len = 0;
                if (mn.Length >= 6 && norm.IndexOf(mn, StringComparison.Ordinal) >= 0) len = mn.Length;
                else if (ms.Length >= 5 && norm.IndexOf(ms, StringComparison.Ordinal) >= 0) len = ms.Length + 1;
                if (len <= 0) continue;
                if (len > bestLen) { best = cand; bestLen = len; tie = false; }
                else if (len == bestLen && best != null && !string.Equals(best.Name, cand.Name, StringComparison.OrdinalIgnoreCase)) tie = true;
            }
            return tie ? null : best;
        }

        public static List<OppoModel> Search(string query)
        {
            string q = (query ?? "").Trim().ToLowerInvariant();
            if (q.Length == 0) return new List<OppoModel>(_models);
            string[] terms = q.Split(new char[] { ' ', '\t', '\u3000' }, StringSplitOptions.RemoveEmptyEntries);
            List<OppoModel> result = new List<OppoModel>();
            for (int i = 0; i < _models.Count; i++)
            {
                OppoModel m = _models[i];
                string hay = (m.Name + " " + m.Brand + " " + m.ProductId + " " + m.Series + " " + string.Join(" ", m.Features)).ToLowerInvariant();
                bool ok = true;
                for (int k = 0; k < terms.Length; k++)
                {
                    if (hay.IndexOf(terms[k], StringComparison.Ordinal) < 0) { ok = false; break; }
                }
                if (ok) result.Add(m);
            }
            return result;
        }
    }

    /// <summary>每台设备手动指定的型号，持久化在 data\oppo-brand-overrides.json。</summary>
    internal static class OppoOverrides
    {
        private static readonly object _sync = new object();

        private static string FilePath
        {
            get { return Path.Combine(AppPaths.DataDir, "oppo-brand-overrides.json"); }
        }

        public static string DeviceKeyOf(DeviceState d)
        {
            if (d == null) return "";
            if (!string.IsNullOrEmpty(d.Key)) return d.Key;
            return "name:" + OppoCatalog.NormalizeName(d.Name);
        }

        private static Dictionary<string, string> LoadAll()
        {
            try
            {
                if (!File.Exists(FilePath)) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string txt = File.ReadAllText(FilePath, Encoding.UTF8);
                if (string.IsNullOrEmpty(txt)) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, string> d = js.Deserialize<Dictionary<string, string>>(txt);
                if (d == null) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                return new Dictionary<string, string>(d, StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private static void SaveAll(Dictionary<string, string> map)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                JavaScriptSerializer js = new JavaScriptSerializer();
                string txt = js.Serialize(map);
                File.WriteAllText(FilePath, txt, new UTF8Encoding(false));
            }
            catch { }
        }

        public static string Get(string deviceKey)
        {
            if (string.IsNullOrEmpty(deviceKey)) return null;
            lock (_sync)
            {
                Dictionary<string, string> map = LoadAll();
                string val;
                return map.TryGetValue(deviceKey, out val) ? val : null;
            }
        }

        public static void Set(string deviceKey, string modelName)
        {
            if (string.IsNullOrEmpty(deviceKey) || string.IsNullOrEmpty(modelName)) return;
            lock (_sync)
            {
                Dictionary<string, string> map = LoadAll();
                map[deviceKey] = modelName;
                SaveAll(map);
            }
        }

        public static void Remove(string deviceKey)
        {
            if (string.IsNullOrEmpty(deviceKey)) return;
            lock (_sync)
            {
                Dictionary<string, string> map = LoadAll();
                if (map.Remove(deviceKey)) SaveAll(map);
            }
        }
    }
}