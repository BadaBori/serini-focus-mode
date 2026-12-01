using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;

namespace FocusMode;

internal sealed class BrowserSetupWindow : Window
{
    public BrowserSetupWindow()
    {
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Grid chrome = Ui.Chrome(this, "브라우저 연결", 560, 475, showMinimize: false);
        var body = new StackPanel { Margin = new Thickness(20, 16, 20, 13) };
        chrome.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var browser = new ComboBox
        {
            ItemsSource = BrowserInstallation.Supported,
            DisplayMemberPath = nameof(BrowserInstallation.Name),
            SelectedIndex = 0,
            Padding = new Thickness(8, 5, 8, 5),
            FontSize = 16,
        };
        AutomationProperties.SetName(browser, "연결할 브라우저");
        body.Children.Add(browser);
        var instructions = Ui.Text("", 15);
        instructions.TextWrapping = TextWrapping.Wrap;
        instructions.Margin = new Thickness(0, 13, 0, 8);
        body.Children.Add(instructions);

        var folder = Ui.Input("", "브라우저 확장 폴더");
        folder.IsReadOnly = true;
        folder.FontSize = 13;
        body.Children.Add(folder);
        var status = Ui.Text("", 13, Ui.Muted);
        status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(0, 9, 0, 10);
        body.Children.Add(status);

        var openFolder = Ui.Button("폴더 열기", () =>
        {
            try
            {
                using Process? _ = Process.Start(new ProcessStartInfo(folder.Text) { UseShellExecute = true });
            }
            catch (Exception error) when (IsSetupError(error))
            {
                status.Text = "확장 폴더를 열 수 없어요. 연결 버튼을 눌러 파일을 다시 준비해 주세요.";
            }
        });
        openFolder.Margin = new Thickness(8, 0, 0, 0);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var connect = Ui.Button("연결하고 설치 화면 열기", async () =>
        {
            if (!browser.IsEnabled || browser.SelectedItem is not BrowserInstallation selected)
            {
                return;
            }
            try
            {
                folder.Text = BrowserConnection.Prepare(selected.Firefox);
                openFolder.IsEnabled = true;
            }
            catch (Exception error) when (IsSetupError(error))
            {
                status.Text = "확장 파일을 준비하지 못했어요. Windows 권한이나 앱 위치를 확인해 주세요.";
                return;
            }

            try
            {
                if (selected.ExtensionPageLaunch() is not { } launch)
                {
                    status.Text = $"확장 파일은 준비됐어요. {selected.Name}을 찾지 못했어요. 브라우저에서 {selected.ExtensionPage}를 직접 열어 주세요.";
                    return;
                }
                browser.IsEnabled = false;
                status.Text = $"{selected.Name}에서 설치 화면을 여는 중이에요.";
                bool opened = await selected.OpenExtensionPageAsync(launch, new WindowInteropHelper(this).Handle);
                status.Text = opened
                    ? $"{selected.Name}에서 설치 화면을 열었어요. 준비된 확장을 선택해 추가해 주세요."
                    : $"확장 파일은 준비됐어요. {selected.ExtensionPage}를 브라우저에서 직접 열어 주세요.";
            }
            catch (Exception error) when (IsSetupError(error))
            {
                status.Text = $"확장 파일은 준비됐어요. {selected.ExtensionPage}를 브라우저에서 직접 열어 주세요.";
            }
            finally
            {
                browser.IsEnabled = true;
            }
        }, primary: true);
        actions.Children.Add(connect);
        actions.Children.Add(openFolder);
        body.Children.Add(actions);

        var privacy = Ui.Text("확장은 Windows 앱에서 차단할 도메인을 받아요. 열린 탭의 주소는 브라우저에서만 비교해요.", 12.5, Ui.Muted);
        privacy.TextWrapping = TextWrapping.Wrap;
        privacy.Margin = new Thickness(0, 13, 0, 7);
        body.Children.Add(privacy);
        var close = Ui.Button("닫기", Close);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        body.Children.Add(close);

        void UpdateInstructions()
        {
            if (browser.SelectedItem is not BrowserInstallation selected)
            {
                return;
            }
            instructions.Text = selected.Firefox
                ? "연결 버튼을 눌러 설치 화면을 열어요. ‘임시 부가 기능 로드’를 누르고 아래 폴더의 manifest.json을 선택하세요. Firefox를 재시작하면 다시 로드해야 해요."
                : "연결 버튼을 눌러 설치 화면을 열어요. 브라우저에서 개발자 모드를 켜고 ‘압축해제된 확장 프로그램 로드’로 아래 폴더를 선택하세요.";
            folder.Text = BrowserConnection.ExtensionFolder(selected.Firefox);
            folder.ToolTip = folder.Text;
            openFolder.IsEnabled = Directory.Exists(folder.Text);
            status.Text = "";
        }

        browser.SelectionChanged += (_, _) => UpdateInstructions();
        UpdateInstructions();
    }

    private static bool IsSetupError(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException or Win32Exception;
}
