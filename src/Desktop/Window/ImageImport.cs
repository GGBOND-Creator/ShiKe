using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private CancellationTokenSource imageWork;

        private void ChooseImage() => PickImage(OpenImageFile);

        private void PickImage(Action<string> selected)
        {
            var dialog = new OpenFileDialog
            {
                Title = "选择一张需要识别的图片",
                Filter = $"图片（PNG、JPG、BMP、GIF、TIFF）|{ImageInput.Filter}",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(this) == true)
                selected(dialog.FileName);
        }

        private void EnableImageDrop()
        {
            AllowDrop = true;
            // 在编辑页不接管拖放，避免用户未保存的内容被新图片覆盖。
            bool Accept(DragEventArgs e) => (panel == "home" || panel == "calendar")
                && e.Data.GetDataPresent(DataFormats.FileDrop);
            PreviewDragOver += (s, e) =>
            {
                if (IsChatDrop(e.GetPosition(conversation), e.Data))
                {
                    e.Effects = messageJob == null ? DragDropEffects.Copy : DragDropEffects.None;
                    e.Handled = true;
                    return;
                }
                if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                    return;
                e.Effects = Accept(e) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            PreviewDrop += (s, e) =>
            {
                if (IsChatDrop(e.GetPosition(conversation), e.Data))
                {
                    e.Handled = true;
                    e.Effects = TryChatImage(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
                    return;
                }
                if (!Accept(e))
                    return;
                e.Handled = true;
                e.Effects = DragDropEffects.Copy;
                OpenDroppedFiles(e.Data.GetData(DataFormats.FileDrop) as string[]);
            };
        }

        internal void OpenDroppedFiles(string[] paths)
        {
            if (paths == null || paths.Length != 1 || !ImageInput.Supports(paths[0]))
            {
                MessageBox.Show(this, "请一次导入一张 PNG、JPG、BMP、GIF 或 TIFF 图片。", "拾刻");
                return;
            }
            OpenImageFile(paths[0]);
        }

        private void OpenImageFile(string path) => _ = ReadImageAsync(() => ImageInput.Open(path));

        internal async Task ReadImageAsync(Func<BitmapSource> load)
        {
            bool fromCalendar = panel == "calendar";
            Action back = fromCalendar ? ShowCalendar : Home;
            Reset("reading-image");
            Bar("图片识别", back);
            var state = DescriptionText("正在本机识别文字…", 15, Ink);
            var progress = new ProgressBar { IsIndeterminate = true, Height = 4, Foreground = BrushOf(Accent) };
            var body = Stack(state, progress.Space(0, 16), LabelText("按 Esc 可取消", 12, Dim).Space(0, 10));
            body.VerticalAlignment = VerticalAlignment.Center;
            ContentArea(body.Space(30, 0, 30, 28));

            using (var job = new CancellationTokenSource())
            {
                imageWork = job;
                BitmapSource picture = null;
                string text = "";
                try
                {
                    var token = job.Token;
                    picture = await Task.Run(load, token);
                    text = await Task.Run(() => ImageInput.ReadAsync(picture, token), token);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    if (job.IsCancellationRequested)
                        return;
                    progress.Visibility = Visibility.Collapsed;
                    state.Foreground = BrushOf(Sun);
                    state.Text = ex is InvalidDataException ? ex.Message :
                        picture == null ? "无法打开图片，请检查文件或将它另存为 PNG。" :
                        "无法识别文字，请检查 Windows 简体中文 OCR 组件。";
                    return;
                }
                finally
                {
                    if (imageWork == job)
                        imageWork = null;
                }

                // 识别期间用户可能已经返回，甚至打开了另一张图。
                if (!job.IsCancellationRequested && !stopped)
                    ReviewImage(picture, text, fromCalendar);
            }
        }

        internal void ReviewImage(BitmapSource picture, string text, bool? fromCalendar = null)
        {
            bool returnToCalendar = fromCalendar ?? (panel == "calendar");
            Action back = returnToCalendar ? ShowCalendar : Home;
            Reset("image-review");
            Bar("图片识别", back);

            var editor = Field(text);
            editor.Height = double.NaN;
            editor.AcceptsReturn = true;
            editor.TextWrapping = TextWrapping.Wrap;
            editor.VerticalContentAlignment = VerticalAlignment.Top;
            editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            editor.Padding = new Thickness(12, 9, 12, 9);
            editor.BorderThickness = new Thickness(0);
            editor.FontSize = 15;
            TextBlock.SetLineHeight(editor, 26);
            AutomationProperties.SetName(editor, "识别文字");

            var note = DescriptionText("", 12);
            var copy = ActionButton("复制文字", Symbol.Copy, () =>
            {
                try
                {
                    Clipboard.SetText(editor.Text);
                    note.Text = "已复制全部文字";
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    note.Text = "剪贴板正被占用，请稍后重试。";
                }
            });
            var extract = ActionButton("提取待办", Symbol.Check, () => Import(editor.Text, "图片识别"), true);
            var aiPlan = ActionButton("AI 计划", Symbol.None, () =>
                OpenAiPlanner(editor.Text, () => ReviewImage(picture, editor.Text, returnToCalendar)))
                .Tool("带入校对后的文字，点击生成前不会发送");
            void UpdateActions()
            {
                copy.IsEnabled = !string.IsNullOrWhiteSpace(editor.Text);
                aiPlan.IsEnabled = copy.IsEnabled;
                extract.IsEnabled = copy.IsEnabled && editor.Text.Length <= 32000;
                note.Foreground = BrushOf(extract.IsEnabled ? Dim : Sun);
                note.Text = !copy.IsEnabled ? "未识别到文字，可手动输入。" :
                    !extract.IsEnabled ? "文字过长，请只保留要提取的部分。" :
                    "仅在本机识别。请核对日期和时间，再提取待办。";
            }
            editor.TextChanged += (s, e) => UpdateActions();
            UpdateActions();

            var actions = Row(copy, aiPlan.Space(8), extract.Space(8));
            actions.HorizontalAlignment = HorizontalAlignment.Right;
            DockIn(ResponsivePair(note, actions, 590, 6).Space(16, 6, 16, 14), Dock.Bottom);
            var right = new DockPanel();
            var caption = Row(LabelText("识别文字", 14, Ink, true), LabelText("可直接修改", 12, Dim).Space(9));
            caption.Height = 32;
            DockPanel.SetDock(caption, Dock.Top);
            right.Children.Add(caption.Space(0, 0, 0, 8));
            var box = Card(editor, "White", 10, 3);
            box.BorderThickness = new Thickness(1);
            box.BorderBrush = BrushOf(Outline);
            right.Children.Add(box);
            ContentArea(ResponsivePair(ImagePreview(picture), right, 590, 14, true).Space(16, 0, 16, 0));
        }

        private static FrameworkElement ImagePreview(BitmapSource picture)
        {
            var image = new Image { Source = picture, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var viewer = new ScrollViewer
            {
                Content = image,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var toggle = LabelText("放大", 12, Accent, true);
            bool zoomed = false;
            viewer.SizeChanged += (s, e) =>
            {
                if (zoomed && e.WidthChanged)
                    image.Width = viewer.ViewportWidth * 2;
            };
            void ToggleFit()
            {
                zoomed = !zoomed;
                viewer.HorizontalScrollBarVisibility = zoomed ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
                image.Width = zoomed ? viewer.ViewportWidth * 2 : double.NaN;
                toggle.Text = zoomed ? "适应宽度" : "放大";
            }
            var size = LabelText($"{picture.PixelWidth} × {picture.PixelHeight}", 12, Dim).Space(9);
            var header = Split(Row(LabelText("原图", 14, Ink, true), size),
                ButtonFor("切换原图缩放", toggle, ToggleFit, Pale, 30));
            header.Height = 32;
            DockPanel.SetDock(header, Dock.Top);
            var panel = new DockPanel();
            panel.Children.Add(header.Space(0, 0, 0, 8));
            panel.Children.Add(Card(viewer, Inset, 10, 10));
            return panel;
        }
    }
}
