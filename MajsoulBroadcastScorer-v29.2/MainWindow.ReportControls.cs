using System.Diagnostics;
using System.IO;
using System.Windows;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private void SaveCurrentReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var scoreSaved = _scoreReportRecorder.SaveCurrent(DateTimeOffset.Now);
            var roundsSaved = _roundReportRecorder.SaveCurrent();
            _roundReportError = null;
            ReportStatusText.Text = scoreSaved || roundsSaved
                ? "对局报告已保存；逐局详情为 CSV、JSON 和文本格式。"
                : "尚未收到可保存的对局数据。";
        }
        catch (IOException exception)
        {
            ReportStatusText.Text = "报告保存失败：" + exception.Message;
        }
    }

    private void OpenReportsFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_scoreReportRecorder.ReportDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                ArgumentList = { _scoreReportRecorder.ReportDirectory },
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            ReportStatusText.Text = "无法打开报告目录：" + exception.Message;
        }
    }

    private void UpdateReportStatus()
    {
        if (ReportStatusText is null)
            return;
        ReportStatusText.Text = _roundReportError ?? (string.IsNullOrWhiteSpace(_roundReportRecorder.GameUuid)
            ? "等待对局；逐局结算与分数记录保存在程序目录的 reports 文件夹。"
            : $"对局 {_roundReportRecorder.GameUuid}：已记录 {_roundReportRecorder.Count} 局结算、{_scoreReportRecorder.CurrentEntryCount} 条分数状态。");
    }
}
