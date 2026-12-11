using Optimizer.Core.Checks;

namespace Optimizer.Core.Tests;

public sealed class ShareDiagnosticsTests
{
    private const string HealthyJson = """
        {"services":[
          {"name":"LanmanServer","status":"Running"},
          {"name":"LanmanWorkstation","status":"Running"},
          {"name":"Spooler","status":"Running"},
          {"name":"fdPHost","status":"Running"},
          {"name":"FDResPub","status":"Running"}
        ],"guest":0,"firewall":3}
        """;

    [Fact]
    public void Parse_AllHealthy_NoProblems()
    {
        var report = ShareDiagnostics.Parse(HealthyJson);

        Assert.Equal(7, report.Items.Count);
        Assert.False(report.HasProblems);
        Assert.All(report.Items, item => Assert.Equal("정상", item.Status));
    }

    [Fact]
    public void Parse_StoppedServer_ReportsProblem()
    {
        var json = HealthyJson.Replace("{\"name\":\"LanmanServer\",\"status\":\"Running\"}",
            "{\"name\":\"LanmanServer\",\"status\":\"Stopped\"}");

        var report = ShareDiagnostics.Parse(json);

        var server = report.Items.Single(item => item.Id == "LanmanServer");
        Assert.Equal("문제", server.Status);
        Assert.Contains("중지됨", server.Detail);
        Assert.True(report.HasProblems);
    }

    [Fact]
    public void Parse_MissingService_IsUnavailable()
    {
        var json = HealthyJson.Replace("{\"name\":\"Spooler\",\"status\":\"Running\"}",
            "{\"name\":\"Spooler\",\"status\":\"Missing\"}");

        var spooler = ShareDiagnostics.Parse(json).Items.Single(item => item.Id == "Spooler");
        Assert.Equal("확인 불가", spooler.Status);
    }

    [Fact]
    public void Parse_GuestEnabled_IsWarning()
    {
        var json = HealthyJson.Replace("\"guest\":0", "\"guest\":1");

        var guest = ShareDiagnostics.Parse(json).Items.Single(item => item.Id == "smb.guest");
        Assert.Equal("주의", guest.Status);
    }

    [Fact]
    public void Parse_NoFirewallRules_IsProblem()
    {
        var json = HealthyJson.Replace("\"firewall\":3", "\"firewall\":0");

        var firewall = ShareDiagnostics.Parse(json).Items.Single(item => item.Id == "fw.sharing");
        Assert.Equal("문제", firewall.Status);
    }

    [Fact]
    public void Parse_QueryFailed_IsUnavailable_NotProblem()
    {
        var json = HealthyJson.Replace("\"firewall\":3", "\"firewall\":-1").Replace("\"guest\":0", "\"guest\":-1");

        var report = ShareDiagnostics.Parse(json);

        Assert.Equal("확인 불가", report.Items.Single(item => item.Id == "fw.sharing").Status);
        Assert.Equal("확인 불가", report.Items.Single(item => item.Id == "smb.guest").Status);
        Assert.False(report.HasProblems);
    }
}
