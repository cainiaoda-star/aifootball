namespace AiFootBall.Core.Models;

/// <summary>
/// 队名别名表：同一个俱乐部在中超/竞彩/500 源里出现两套写法时，统一到一个「规范名」。
///
/// 为什么需要独立的类（2026-11-08）：原来这张表私藏在 <see cref="ScorelineModel"/> 里，
/// 只在「精确匹配失败」时才查。于是「索尔纳」和「AIK索尔纳」两个写法**都在库里有样本**时，
/// 精确匹配先命中，别名永远不生效——模型把一支队当成两支，各自只有 55 / 205 场。
/// 那支队叫 AIK 索尔纳（瑞典超），教练组、球探、赔率商都用同一个队，只是译名带了「AIK」。
///
/// 现在的用法：
///   · <see cref="Canonical"/> —— 拟合前把样本队名归一，攻防样本才会真正合并；
///   · <see cref="FormsOf"/>   —— 查库（近期战绩、俱乐部画像）时把写法全部展开，别漏历史；
///   · <see cref="Map"/>       —— <see cref="ScorelineModel.Resolve"/> 的兜底查表。
///
/// **入表标准**（和联赛名表一致）：只收人工确认过的同一支球队。字面相似一律不入表——
/// 猜错会把两支不同球队的攻防样本混在一起，比不合并危险得多。
/// </summary>
public static class TeamAliases
{
    /// <summary>别名 → 规范名。规范名必须是 FbMatch 里真实存在、且样本更多的那个写法。</summary>
    public static readonly IReadOnlyDictionary<string, string> Map =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["圣吉联合"] = "圣吉罗斯",
            ["圣吉罗斯联合"] = "圣吉罗斯",

            // 竞彩简称与数据源全称**用字不同**、子序列规则推不出来的（2026-11-08 加）。
            // 「巴萨」对「巴塞罗那」：巴命中、萨不在其中（塞≠萨），子序列直接失败；
            // 退到全局子序列又会撞上巴萨克圣星/巴萨拉兵库/巴萨诺/蒙巴萨 等一串，
            // 判成歧义 → 整场 unknown-team → 不出注。
            // 代价：西甲最热的一场（马竞 vs 巴萨，客胜 51%、赔率 1.63）被静默丢掉。
            // 这类「改字不缩写」的译名差异规则永远推不出来，只能人工收。
            ["巴萨"] = "巴塞罗那",

            // 北单译名 vs 数据源译名差异（2026-11-05 逐条人工核实，目标名在 FbMatch 里真实存在）。
            // 只收「字符串规则推不出来」的同音/形近译名差异；前后缀、子序列能推的一律不入表。
            ["上海上港"] = "上海海港",
            ["中岸水手"] = "中央海岸水手",
            ["云达不来梅"] = "云达不莱梅",
            ["伊韦尔东体育"] = "伊韦尔顿",
            ["休斯敦迪纳摩"] = "休斯顿迪纳摩",
            ["佩纳菲耶尔"] = "佩纳菲尔",
            ["兰斯克鲁纳"] = "兰斯科罗纳",
            ["兰黑姆"] = "兰赫姆",
            ["利文斯顿"] = "利云斯顿",
            ["北安普顿"] = "北安普敦",
            ["南安普顿"] = "南安普敦",
            ["卡坦扎罗"] = "卡坦萨罗",
            ["卡萨皮亚"] = "卡萨匹亚",
            ["吉尔维森特"] = "吉维森特",
            ["吉林汉姆"] = "吉灵汉姆",
            ["圣塔克拉拉"] = "圣克拉拉",
            ["圣特赖登"] = "圣图尔登",
            ["埃克塞特城"] = "埃克赛特城",
            ["埃格尔松"] = "埃格尔森德",
            ["基马诺克"] = "基尔马诺克",
            ["大田韩亚市民"] = "大田市民",
            ["奥利韦伦斯"] = "奥利维伦斯",
            ["奥洛穆茨"] = "奥洛莫茨",
            ["奥达克斯意大利人"] = "奥达科斯意大利人",
            ["富恩拉夫拉达"] = "富恩拉布雷达",
            ["布杰约维采迪纳摩"] = "布德约维茨迪纳摩",
            ["布莱顿"] = "布赖顿",
            ["帕尔杜比采"] = "帕尔杜比斯",
            ["弗罗西诺内"] = "弗洛西诺内",
            ["摩雷伦塞"] = "摩雷伦斯",
            ["斯托姆加斯特"] = "斯特罗姆加斯特",
            ["斯洛瓦茨科"] = "斯洛瓦科",
            ["斯蒂夫尼奇"] = "斯蒂文尼奇",
            ["格兰纳达"] = "格拉纳达CF",
            ["桑讷菲尤尔"] = "桑纳菲尤尔",
            ["法尔肯贝里"] = "法尔肯堡",
            ["波代诺内"] = "波德诺内",
            ["波尔蒂芒斯"] = "波尔蒂芒尼斯",
            ["波特兰伐木者"] = "波特兰伐木工",
            ["浦项铁人"] = "浦项制铁",
            ["海尔蒙德体育"] = "海尔蒙特",
            ["清水心跳"] = "清水鼓动",
            ["温哥华白浪"] = "温哥华白帽",
            ["湘南比马"] = "湘南海洋",
            ["特普利采"] = "特普利斯",
            ["磐田山叶"] = "磐田喜悦",
            ["福塔莱萨"] = "福塔雷萨",
            ["科切斯特联"] = "科尔切斯特联",
            ["科森扎"] = "科森察",
            ["米涅罗竞技"] = "米内罗竞技",
            ["米涅罗美洲"] = "米内罗美洲",
            ["索非亚中央陆军"] = "索菲亚中央陆军",
            ["索非亚列夫斯基"] = "索菲亚利夫斯基",
            ["纽布莱恩斯"] = "纽夫莱恩斯",
            ["聚尔特瓦勒海姆"] = "聚尔特瓦雷赫姆",
            ["莱斯特城"] = "莱切斯特城",
            ["蔚山HD"] = "蔚山现代",
            ["西布朗维奇"] = "西布罗姆维奇",
            ["西悉尼流浪者"] = "西悉尼漫步者",
            ["赫塔菲"] = "赫塔费",
            ["金泽萨维根"] = "金泽塞维根",
            ["防卫与正义"] = "防御与正义",
            ["阿尔梅利亚"] = "阿尔梅里亚",
            ["阿莫雷维耶塔"] = "阿莫雷别塔",
            ["韦斯特洛"] = "韦斯特鲁",
            ["马略卡"] = "马洛卡",
            ["鸟栖砂岩"] = "鸟栖沙岩",

            // 2026-11-08 联赛名对齐时顺带补的两条：联赛名一修，场上就轮到队名了。
            // 洛城银河 vs 洛杉矶银河：「城」不在目标名里，子序列推不出来（洛杉矶银河 = 洛,杉,矶,银,河）。
            // 库奥皮奥 vs 库普斯：KuPS 的两个中文译名，任何一个字符串规则都推不出来。
            ["洛城银河"] = "洛杉矶银河",
            ["库奥皮奥"] = "库普斯",

            // 2026-11-14（1419319 事件）：竞彩把「大宫松鼠」写成了「大宫松鼠RB」（红牛冠名）。
            // 库内 2026 赛季 39 场全部叫「大宫松鼠」，子序列规则只允许查询名更短，
            // 这次反过来 → 整场被当成「模型不认识」丢失。入表后训练与解析共用同一个规范名。
            ["大宫松鼠RB"] = "大宫松鼠",

            // 2026-11-14（第十一轮）：竞彩**简称**与数据源全称差异，规则完全推不出来。
            // 两条都有独立库检凭证（`FbMatch` 近 18 个月，Status=3）：
            //   · 谢周三：库里根本没有「谢周三」这个名字，只有「谢菲尔德星期三」74 场
            //     （全量 332 场，最新 2026-11-12）。同核心名的「谢周三U21」31 场、「谢周三U18」1 场
            //     是**梯队**——别名只指向一线队，梯队仍靠 SameIdentity 挡住，不会被并进来。
            //   · 不来梅：库里只有「云达不莱梅」58 场。同前缀的「云达不莱梅青年队」52、
            //     「云达不莱梅女足」48、「云达不莱梅U19」34、「云达不莱梅C队」2、
            //     「JFV不来梅U19」1、「不莱梅港」48（另一家俱乐部）—— 一条都不许合并。
            // 键必须与库内规范名一致：Canonical 是**精确匹配**表，只认这一种写法。
            ["谢周三"] = "谢菲尔德星期三",
            ["不来梅"] = "云达不莱梅",

            // 2026-11-19（周四001，MatchId 1362504）：竞彩客队写成「布拉干蒂诺RB」，
            // 同一 TeamId 3343 的完场样本全叫「巴甘蒂诺」（巴甲 233、巴圣锦 74、南俱杯 41、
            // 巴西杯 20、解放者杯 10、球会友谊 1，2021-01-07 至 2026-11-03）。
            // 核心名去 RB 后是「布拉干蒂诺」，和「巴甘蒂诺」不是同一串字，子序列也推不出来。
            // 规范名取样本更多的「巴甘蒂诺」。不指向：
            //   · 布拉干蒂诺RB青年队（TeamId 38206）、布拉干蒂诺女足（TeamId 76136）
            //   · 布拉干萨（TeamId 3927，葡杯/葡锦标，另一家俱乐部；对照表低置信候选，已排除）
            ["布拉干蒂诺RB"] = "巴甘蒂诺",

            // 2026-11-08 用户拍板：同一支 AIK 索尔纳（瑞典超）。
            // 库里「AIK索尔纳」205 场（2021 起，最新 2026-11-08）、「索尔纳」55 场（2024-07~2025-08
            // 那段窗口的源换过写法）。规范名取样本更多的「AIK索尔纳」，合并后瑞典超 176 场。
            // 不合并的代价是模型把一支队当两支，各自攻防估计都偏薄（3 场门槛过得去，但噪声大）。
            ["索尔纳"] = "AIK索尔纳",

            // 2026-12-29（周二011 / MatchId 1426310，英冠 米尔沃尔 vs 朴茨茅斯）：
            // 竞彩写「朴次茅斯」（FbMatch=0 场），北单与 FbMatch 全写「朴茨茅斯」（344 场，FitTeam 82 场）。
            // 次≠茨 导致子序列失效，触发 name-unresolved 阻塞 2026-12-29 11:40 整轮发布。
            ["朴次茅斯"] = "朴茨茅斯",

            // 2026-12-30（周三009 / MatchId 1438267，葡超 埃斯托里 vs 阿尔维卡）：
            // 竞彩写「埃斯托里」（FbMatch 按本名 0 场），北单与 FbMatch 写「埃斯托里尔」（近 18 月 57 场）。
            // TeamId 1616=埃斯托里、87048=埃斯托里尔 指向同一俱乐部；与朴次茅斯同类，属改字简称，须显式别名。
            ["埃斯托里"] = "埃斯托里尔",

            // 2026-12-30（周三009 / 北单59，同场 MatchId 1438267）：
            // 竞彩写「阿尔维卡」（FbMatch 按本名 0 场），FbMatch 与 TeamId 577 全写「艾华卡」（近 18 月 58 场，葡超 49）。
            // 北单59 写「阿维卡」、周六027 竞彩「阿尔维卡 vs 卡萨皮亚」对应 FbMatch「艾华卡 vs 卡萨匹亚」同 TeamId 577；
            // 非 AVS(TeamId 14405)、非阿罗卡(5551)、非「阿尔维卡足球俱乐部B队」。规范名取样本更多的「艾华卡」。
            ["阿尔维卡"] = "艾华卡",

            // 2026-12-29（周二012 / MatchId 1426322，英冠 沃特福德 vs 狼队）：
            // 竞彩写「伍尔弗汉普顿」（FbMatch=0 场），北单与 FbMatch 全写「狼队」（294 场，FitTeam 76 场）。
            // 两套完全不同的中文队名，此前静默判为 thin-sample 丢场。
            ["伍尔弗汉普顿"] = "狼队",
        };

    /// <summary>正在生效的别名。没有覆盖文件时与 <see cref="Map"/> 相同。</summary>
    private static Dictionary<string, string> _live = new(Map, StringComparer.Ordinal);

    /// <summary>规范名 → 全部写法（含自身）。查库时用它展开，避免只查到一半历史。</summary>
    private static Dictionary<string, string[]> _forms = BuildForms(_live);

    private static readonly object Gate = new();
    private static int _loaded;
    private static AliasOverlayReport _report = AliasOverlayReport.Absent("尚未读取覆盖文件");

    public const string OverlayFileName = "team-aliases.overlay.txt";

    private static Dictionary<string, string[]> BuildForms(IReadOnlyDictionary<string, string> map)
    {
        var grouped = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (alias, canonical) in map)
        {
            if (!grouped.TryGetValue(canonical, out var list)) grouped[canonical] = list = new List<string>(2);
            if (!list.Contains(alias, StringComparer.Ordinal)) list.Add(alias);
        }

        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (canonical, aliases) in grouped)
        {
            var all = new List<string>(aliases.Count + 1) { canonical };
            all.AddRange(aliases);
            result[canonical] = all.ToArray();
        }
        return result;
    }

    /// <summary>生效表查找。解析和归一都走这里，覆盖层才会进核对闸门。</summary>
    public static bool TryGet(string? name, out string canonical)
    {
        canonical = "";
        if (string.IsNullOrWhiteSpace(name)) return false;
        EnsureLoaded();
        var live = _live;
        return live.TryGetValue(name.Trim(), out canonical!);
    }

    /// <summary>归一到一个写法。不在表里的原样返回（去空白），保证调用方不必判空表。</summary>
    public static string Canonical(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var n = name.Trim();
        EnsureLoaded();
        var live = _live;

        // 两跳保护：万一以后有人写了 A→B、B→C，也能收敛到 C，不会来回震荡
        for (var hop = 0; hop < 3 && live.TryGetValue(n, out var next); hop++)
        {
            if (string.Equals(next, n, StringComparison.Ordinal)) break;
            n = next;
        }
        return n;
    }

    /// <summary>
    /// 程序目录里如果有 <see cref="OverlayFileName"/>，首次归一时读入。
    /// 没有文件就只用编译表。删掉文件并重启即回到编译表。
    /// </summary>
    public static void EnsureLoaded()
    {
        if (Volatile.Read(ref _loaded) == 1) return;
        lock (Gate)
        {
            if (_loaded == 1) return;
            var path = Path.Combine(AppContext.BaseDirectory, OverlayFileName);
            if (!File.Exists(path))
            {
                _report = AliasOverlayReport.Absent(path);
            }
            else
            {
                try
                {
                    _report = ApplyUnlocked(path, File.ReadAllText(path));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _live = new Dictionary<string, string>(Map, StringComparer.Ordinal);
                    _forms = BuildForms(_live);
                    _report = AliasOverlayReport.ReadFailed(path, ex);
                }
            }
            Volatile.Write(ref _loaded, 1);
        }
    }

    /// <summary>读一份覆盖文本并替换生效表。编译表本身不变。单测和应急加载都走这里。</summary>
    public static AliasOverlayReport LoadOverlayText(string path, string text)
    {
        lock (Gate)
        {
            _report = ApplyUnlocked(path, text);
            Volatile.Write(ref _loaded, 1);
            return _report;
        }
    }

    public static AliasOverlayReport CurrentOverlay => _report;

    /// <summary>丢掉覆盖，回到编译表。下一次 <see cref="EnsureLoaded"/> 会重新读程序目录。</summary>
    public static void ResetOverlay()
    {
        lock (Gate)
        {
            _live = new Dictionary<string, string>(Map, StringComparer.Ordinal);
            _forms = BuildForms(_live);
            _report = AliasOverlayReport.Absent("已回退到编译表");
            Volatile.Write(ref _loaded, 0);
        }
    }

    private static AliasOverlayReport ApplyUnlocked(string path, string text)
    {
        var live = new Dictionary<string, string>(Map, StringComparer.Ordinal);
        var accepted = new List<string>();
        var rejected = new List<string>();
        var lineNo = 0;
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0 || eq == line.Length - 1 || line.IndexOf('=', eq + 1) >= 0)
            {
                rejected.Add($"第{lineNo}行格式不是「别名=规范名」，已拒绝");
                continue;
            }
            var alias = line[..eq].Trim();
            var canonical = line[(eq + 1)..].Trim();
            var reason = RejectReason(alias, canonical, live);
            if (reason.Length > 0)
            {
                rejected.Add($"第{lineNo}行 {alias}={canonical}：{reason}");
                continue;
            }
            if (live.TryGetValue(alias, out var existing) && string.Equals(existing, canonical, StringComparison.Ordinal))
            {
                accepted.Add($"{alias}={canonical}（与编译表相同）");
                continue;
            }
            live[alias] = canonical;
            accepted.Add($"{alias}={canonical}");
        }

        _live = live;
        _forms = BuildForms(live);
        return new AliasOverlayReport(path, accepted, rejected);
    }

    private static string RejectReason(string alias, string canonical, IReadOnlyDictionary<string, string> live)
    {
        if (alias.Length == 0 || canonical.Length == 0) return "名字为空";
        if (string.Equals(alias, canonical, StringComparison.Ordinal)) return "不许指向自己";
        if (!string.Equals(TeamNames.HierarchyMark(alias), TeamNames.HierarchyMark(canonical), StringComparison.Ordinal))
            return "梯队层次不同，拒绝把一线队绑到青年队、女足或其他层次";
        if (Map.TryGetValue(alias, out var compiled)
            && !string.Equals(compiled, canonical, StringComparison.Ordinal))
            return $"与编译表冲突（编译表是 {compiled}），本行不覆盖";
        if (live.TryGetValue(alias, out var prior)
            && !string.Equals(prior, canonical, StringComparison.Ordinal))
            return $"与本文件较早一行冲突（已是 {prior}）";
        var hop = canonical;
        for (var i = 0; i < 3 && live.TryGetValue(hop, out var next); i++)
        {
            if (string.Equals(next, alias, StringComparison.Ordinal)) return "会形成循环";
            hop = next;
        }
        return "";
    }

    /// <summary>
    /// 这个写法在库里可能出现的所有名字（含规范名）。不在表里的返回单元素数组。
    /// 仓储拿它拼 SQL IN，才能把换写法之前的比赛也捞进来。
    /// </summary>
    public static IReadOnlyList<string> FormsOf(string? name)
    {
        var canonical = Canonical(name);
        if (canonical.Length == 0) return Array.Empty<string>();
        var forms = _forms;
        return forms.TryGetValue(canonical, out var found) ? found : new[] { canonical };
    }

    /// <summary>按键的序数排序，供留痕哈希。含已加载的覆盖，没有覆盖时等于编译表。</summary>
    public static IEnumerable<(string From, string To)> FingerprintPairs()
    {
        EnsureLoaded();
        return _live.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value));
    }

    /// <summary>是否登记在案（诊断/单测用）。含覆盖层。</summary>
    public static bool IsKnown(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        EnsureLoaded();
        return _live.ContainsKey(name.Trim());
    }
}

/// <summary>覆盖文件的查核结果。拒绝的行不会进生效表。</summary>
public sealed class AliasOverlayReport
{
    public AliasOverlayReport(string path, IReadOnlyList<string> accepted, IReadOnlyList<string> rejected, string? readError = null)
    {
        Path = path;
        Accepted = accepted;
        Rejected = rejected;
        ReadError = readError ?? "";
    }

    public string Path { get; }
    public IReadOnlyList<string> Accepted { get; }
    public IReadOnlyList<string> Rejected { get; }
    public string ReadError { get; }
    public bool HasRejection => Rejected.Count > 0;
    public bool HasReadFailure => ReadError.Length > 0;

    public static AliasOverlayReport Absent(string path) => new(path, Array.Empty<string>(), Array.Empty<string>());

    public static AliasOverlayReport ReadFailed(string path, Exception ex)
        => new(path, Array.Empty<string>(), Array.Empty<string>(), ex.GetType().Name + ": " + ex.Message);

    public override string ToString()
    {
        if (HasReadFailure)
            return $"覆盖 {Path}；读取失败 {ReadError}；未改编译表；采用 无；拒绝 无";
        var ok = Accepted.Count == 0 ? "无" : string.Join("；", Accepted);
        var bad = Rejected.Count == 0 ? "无" : string.Join("；", Rejected);
        return $"覆盖 {Path}；采用 {ok}；拒绝 {bad}";
    }
}
