using System.Text;
using AiFootBall.Core.Models.LottoD3;

var anchor = LottoD3SolarCalendar.JiaZiAnchor;
var gan = new[] { '\u7532', '\u4e59', '\u4e19', '\u4e01', '\u620a', '\u5df1', '\u5e9a', '\u8f9b', '\u58ec', '\u7678' };
var zhi = new[] { '\u5b50', '\u4e11', '\u5bc5', '\u536f', '\u8fb0', '\u5df3', '\u5348', '\u672a', '\u7533', '\u9149', '\u620c', '\u4ea5' };
var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("China Standard Time"));
var sb = new StringBuilder();
sb.AppendLine("# doc");
for (var i = 0; i < 60; i++)
{
    var sample = anchor.AddDays(i);
    var cal = LottoD3SolarCalendar.Compute(sample);
    var core = LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
    var recent = FindRecentSameIndex(i, anchor);
    var recentCal = LottoD3SolarCalendar.Compute(recent);
    var triple = $"{WxCn(cal.DayWuxing1)}/{WxCn(cal.DayWuxing2)}/{WxCn(cal.DayWuxing3)}";
    var recentTriple = $"{WxCn(recentCal.DayWuxing1)}/{WxCn(recentCal.DayWuxing2)}/{WxCn(recentCal.DayWuxing3)}";
    var gz = $"{gan[i % 10]}{zhi[i % 12]}";
    sb.AppendLine($"| {i} | {gz} | {gan[i % 10]} | {zhi[i % 12]} | {WxCn(cal.GanWuxing)} | {WxCn(cal.ZhiWuxing)} | {sample:yyyy-MM-dd} | {WxCn(cal.DayTailWuxing)} | {triple} | {WxCn(core.CoreWuxing)} | {WxCn(core.InfluenceWuxing)} | {core.Reason} | {recent:yyyy-MM-dd} | {recentTriple} |");
}
Console.OutputEncoding = Encoding.UTF8;
Console.Write(sb.ToString());
static DateOnly FindRecentSameIndex(int index, DateOnly anchor)
{
    var start = new DateOnly(2025, 1, 1);
    for (var d = start; d.Year <= 2036; d = d.AddDays(1))
    {
        if ((d.DayNumber - anchor.DayNumber) % 60 == index) return d;
    }
    return start;
}
static string WxCn(char c) => c switch { 'W' => "\u6c34", 'M' => "\u6728", 'F' => "\u706b", 'T' => "\u571f", 'G' => "\u91d1", _ => c.ToString() };