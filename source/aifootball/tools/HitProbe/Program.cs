using System.Diagnostics;
using AiFootBall.Data;
var cs = Environment.GetEnvironmentVariable("AIFOOTBALL_CONNECTION") ?? "Server=localhost,1433;Database=AiFootBall;User Id=sa;Password=;TrustServerCertificate=True;Encrypt=False";
var repo = new BettingRepository(new SqlConnectionFactory(cs));
var sw = Stopwatch.StartNew();
try {
  var rows = await repo.GetHitTrainingRowsAsync();
  Console.WriteLine($"rows={rows.Count} ms={sw.ElapsedMilliseconds}");
} catch (Exception ex) {
  Console.WriteLine($"fail ms={sw.ElapsedMilliseconds} {ex.Message}");
}
