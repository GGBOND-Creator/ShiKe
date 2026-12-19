using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        // 草稿只在当前窗口存活。原图、路径和未确认的文字都不进入日程库。
        private sealed class ChatPhoto
        {
            public BitmapSource Picture;
            public string Text = "";
            public string Error = "";
            public CancellationTokenSource Work;
            public bool Loading => Work != null;
            public bool Ready => !Loading && !string.IsNullOrWhiteSpace(Text);
        }

        private ChatPhoto chatImage;
        private Border photoPreview;
        internal Func<BitmapSource, CancellationToken, Task<string>> RecognizeChatImage = ImageInput.ReadAsync;

        private static bool ContainsPhoto(IDataObject data) => data != null &&
            (data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(DataFormats.Bitmap)
             || data.GetDataPresent("PNG") || data.GetDataPresent("image/png"));

        internal bool IsChatDrop(Point location, IDataObject data) =>
            conversation.IsVisible && new Rect(conversation.RenderSize).Contains(location) && ContainsPhoto(data);

        private void ShowChatHint(string message)
        {
            chatHint = message;
            updateComposer?.Invoke();
        }

        private bool PasteChatImage()
        {
            try
            {
                return TryChatImage(Clipboard.GetDataObject());
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                ShowChatHint("剪贴板正被占用，请稍后重试。");
                return true;
            }
        }

        // 截图工具可能提供位图或 PNG 流。返回 false 时继续让 WPF 粘贴普通文字。
        internal bool TryChatImage(IDataObject data)
        {
            if (!ContainsPhoto(data))
                return false;
            if (!CanAttach())
                return true;
            try
            {
                if (data.GetDataPresent(DataFormats.FileDrop))
                {
                    var paths = data.GetData(DataFormats.FileDrop) as string[];
                    if (paths == null || paths.Length != 1 || !ImageInput.Supports(paths[0]))
                        ShowChatHint("请一次放入一张 PNG、JPG、BMP、GIF 或 TIFF 图片。");
                    else
                        AttachChatFile(paths[0]);
                    return true;
                }

                // 在 UI 线程读取剪贴板并冻结副本，后台识别不再依赖剪贴板或拖放对象。
                BitmapSource image;
                if (data.GetData(DataFormats.Bitmap) is BitmapSource source)
                    image = ImageInput.Snapshot(source);
                else
                {
                    var png = data.GetData("PNG") ?? data.GetData("image/png");
                    if (png is Stream stream)
                        image = ImageInput.Decode(stream);
                    else if (png is byte[] bytes)
                    {
                        using (var buffer = new MemoryStream(bytes, false))
                            image = ImageInput.Decode(buffer);
                    }
                    else
                        throw new InvalidDataException("无法读取这张截图，请重新截图或选择图片文件。");
                }
                _ = AttachPhotoAsync(() => image);
            }
            catch (InvalidDataException ex) { ShowChatHint(ex.Message); }
            catch (Exception) { ShowChatHint("图片读取失败，请重新复制或选择文件。"); }
            return true;
        }

        private bool CanAttach()
        {
            if (messageJob != null)
                ShowChatHint("请等当前请求结束后再添加图片。");
            else if (chatImage != null)
                ShowChatHint("一次可附一张图，请先移除当前图片。");
            else
                return true;
            return false;
        }

        private void AttachChatFile(string path)
        {
            if (CanAttach())
                _ = AttachPhotoAsync(() => ImageInput.Open(path));
        }

        private async Task AttachPhotoAsync(Func<BitmapSource> read)
        {
            using (var job = new CancellationTokenSource())
            {
                var photo = new ChatPhoto { Work = job };
                chatImage = photo;
                chatHint = "";
                updateComposer?.Invoke();
                try
                {
                    var token = job.Token;
                    photo.Picture = await Task.Run(read, token);
                    token.ThrowIfCancellationRequested();
                    updateComposer?.Invoke();
                    photo.Text = await Task.Run(() => RecognizeChatImage(photo.Picture, token), token);
                    if (string.IsNullOrWhiteSpace(photo.Text))
                        photo.Error = "没有识别到文字，请手动填写或换张图片。";
                }
                catch (OperationCanceledException) when (job.IsCancellationRequested) { }
                catch (Exception ex)
                {
                    photo.Error = ex is InvalidDataException ? ex.Message : photo.Picture == null ?
                        "无法打开图片，请选择其他图片。" : "未能识别，可手动输入或检查中文 OCR 组件。";
                }
                finally
                {
                    photo.Work = null;
                    if (chatImage == photo && !stopped)
                    {
                        chatHint = photo.Error;
                        if (photo.Picture == null)
                            chatImage = null;
                        updateComposer?.Invoke();
                    }
                }
            }
        }

        private void RemoveChatImage()
        {
            var previous = chatImage;
            chatImage = null;
            previous?.Work?.Cancel();
            chatHint = "";
            ClosePhotoPreview();
            if (!stopped)
                updateComposer?.Invoke();
        }

        private FrameworkElement PhotoRow(ChatPhoto photo, Action refreshHint)
        {
            var image = new Image { Source = photo.Picture, Stretch = Stretch.Uniform, Margin = new Thickness(2) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var preview = ButtonFor("查看对话图片", image, () => OpenPhotoPreview(photo.Picture), Raised, -1, 0)
                .Tool("放大查看原图");
            preview.Width = 76;
            preview.IsEnabled = photo.Picture != null;
            var remove = Small("移除图片", Symbol.Close, RemoveChatImage).Tool("移除图片及其识别文字");
            remove.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement content;
            if (photo.Loading)
                content = LabelText("正在本机识别…", 12, Accent);
            else
            {
                var edit = Field(photo.Text);
                edit.Height = double.NaN;
                edit.BorderThickness = new Thickness(0);
                edit.Padding = new Thickness(5, 3, 4, 3);
                edit.FontSize = 12;
                edit.AcceptsReturn = true;
                edit.TextWrapping = TextWrapping.Wrap;
                edit.VerticalContentAlignment = VerticalAlignment.Top;
                edit.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                edit.Tool("可修改图片中的文字，核对后再发送");
                AutomationProperties.SetName(edit, "图片文字");
                edit.TextChanged += (s, e) =>
                {
                    photo.Text = edit.Text;
                    chatHint = photo.Error = "";
                    refreshHint();
                };
                content = edit;
            }
            return Card(Split(preview.Space(0, 0, 6), Split(content, remove.Space(3)), false), Pale, 9, 3);
        }

        private void OpenPhotoPreview(BitmapSource picture)
        {
            ClosePhotoPreview();
            var close = Small("关闭图片预览", Symbol.Close, ClosePhotoPreview);
            var view = new DockPanel();
            DockPanel.SetDock(close, Dock.Top);
            close.HorizontalAlignment = HorizontalAlignment.Right;
            view.Children.Add(close);
            view.Children.Add(ImagePreview(picture));
            photoPreview = Card(view, Paper, 16, 12);
            workspace.Children.Add(photoPreview);
            close.Focus();
        }

        private void ClosePhotoPreview()
        {
            if (photoPreview == null)
                return;
            workspace.Children.Remove(photoPreview);
            photoPreview = null;
        }
    }
}
