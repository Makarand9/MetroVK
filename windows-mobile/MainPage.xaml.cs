using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using VKMetroW10M.Models;
using VKMetroW10M.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Foundation.Metadata;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace VKMetroW10M
{
    public sealed partial class MainPage : Page
    {
        private readonly VkStorageService _storage = new VkStorageService();
        private readonly VkApiService _api = new VkApiService();
        private readonly List<string> _logs = new List<string>();

        private string _feedNextFrom = "";
        private long _activePeerId = 0;
        private long _commentOwnerId = 0;
        private long _commentPostId = 0;
        private string _activePhotoUrl = "";
        private string _activeVideoFallbackUrl = "";
        private string _friendsMode = "all";
        private List<VkUser> _cachedFriends = new List<VkUser>();

        private static readonly SolidColorBrush AccentBrush = new SolidColorBrush(Color.FromArgb(255, 0, 119, 255));
        private static readonly SolidColorBrush WhiteBrush = new SolidColorBrush(Colors.White);
        private static readonly SolidColorBrush SubBrush = new SolidColorBrush(Color.FromArgb(255, 145, 145, 145));
        private static readonly SolidColorBrush LineBrush = new SolidColorBrush(Color.FromArgb(255, 32, 32, 32));
        private static readonly SolidColorBrush GreenBrush = new SolidColorBrush(Color.FromArgb(255, 16, 185, 129));
        private static readonly SolidColorBrush RedBrush = new SolidColorBrush(Color.FromArgb(255, 232, 17, 35));

        public MainPage()
        {
            this.InitializeComponent();
            this.Loaded += MainPage_Loaded;
            SystemNavigationManager.GetForCurrentView().BackRequested += MainPage_BackRequested;
        }

        private async void MainPage_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyPhoneStatusBar();
            await _storage.LoadAsync();
            AppIdBox.Text = string.IsNullOrWhiteSpace(_storage.Settings.CustomAppId) ? "6121396" : _storage.Settings.CustomAppId;
            StatusTextBox.Text = _storage.Settings.UserStatus ?? "";
            if (!string.IsNullOrWhiteSpace(_storage.Settings.AccessToken))
            {
                _api.SetToken(_storage.Settings.AccessToken);
                HeaderUserTxt.Text = _storage.Settings.UserName ?? "";
                AccountStatusTxt.Text = "Signed in as " + (_storage.Settings.UserName ?? "VK User");
                Log("VK Metro v0.0.2.3 ready.");
                await LoadActivePivotAsync();
                try { await _api.SetOnlineAsync(); } catch { }
            }
            else
            {
                Log("VK Metro v0.0.2.3 ready. Sign in on settings.");
                MainPivot.SelectedIndex = 10;
            }
        }

        private void Page_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Native auto-rotation handled by Windows 10 Mobile
        }

        private void MainPage_BackRequested(object sender, BackRequestedEventArgs e)
        {
            if (VideoOverlay.Visibility == Visibility.Visible) { CloseVideo(); e.Handled = true; return; }
            if (PhotoOverlay.Visibility == Visibility.Visible) { PhotoOverlay.Visibility = Visibility.Collapsed; e.Handled = true; return; }
            if (ComposerOverlay.Visibility == Visibility.Visible) { ComposerOverlay.Visibility = Visibility.Collapsed; e.Handled = true; return; }
            if (DetailOverlay.Visibility == Visibility.Visible) { DetailOverlay.Visibility = Visibility.Collapsed; e.Handled = true; return; }
            if (ChatOverlay.Visibility == Visibility.Visible) { ChatOverlay.Visibility = Visibility.Collapsed; e.Handled = true; return; }
        }

        private void ApplyPhoneStatusBar()
        {
            try
            {
                if (!ApiInformation.IsTypePresent("Windows.UI.ViewManagement.StatusBar")) return;
                Type sbType = Type.GetType("Windows.UI.ViewManagement.StatusBar, Windows, ContentType=WindowsRuntime");
                if (sbType == null) return;
                MethodInfo getForView = sbType.GetRuntimeMethod("GetForCurrentView", new Type[0]);
                if (getForView == null) return;
                object sb = getForView.Invoke(null, null);
                if (sb == null) return;
                PropertyInfo bgProp = sbType.GetRuntimeProperty("BackgroundColor");
                if (bgProp != null) bgProp.SetValue(sb, Color.FromArgb(255, 0, 0, 0));
                PropertyInfo opProp = sbType.GetRuntimeProperty("BackgroundOpacity");
                if (opProp != null) opProp.SetValue(sb, 1.0);
                PropertyInfo fgProp = sbType.GetRuntimeProperty("ForegroundColor");
                if (fgProp != null) fgProp.SetValue(sb, Colors.White);
            }
            catch { }
        }

        private void Log(string msg)
        {
            _logs.Insert(0, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg);
            if (_logs.Count > 50) _logs.RemoveAt(_logs.Count - 1);
            ConsoleTxt.Text = string.Join("\n", _logs);
        }

        private async void ShowToast(string msg)
        {
            ToastTxt.Text = msg;
            ToastBar.Visibility = Visibility.Visible;
            await Task.Delay(2500);
            ToastBar.Visibility = Visibility.Collapsed;
        }

        private static string FormatUnix(long unix)
        {
            if (unix <= 0) return "";
            DateTime dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix).ToLocalTime();
            return dt.Date == DateTime.Today ? dt.ToString("HH:mm") : dt.ToString("dd MMM HH:mm");
        }

        private static string FormatBytes(long b)
        {
            string[] u = { "B", "KB", "MB", "GB" };
            double v = b;
            int idx = 0;
            while (v >= 1024 && idx < u.Length - 1) { v /= 1024.0; idx++; }
            return v.ToString("0.0") + " " + u[idx];
        }

        private async void MainPivot_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_api.HasToken) await LoadActivePivotAsync();
        }

        private async Task LoadActivePivotAsync()
        {
            int idx = MainPivot.SelectedIndex;
            if (idx == 0 && FeedHost.Children.Count == 0) await LoadFeedAsync(false);
            else if (idx == 1 && MessagesHost.Children.Count == 0) await LoadMessagesAsync();
            else if (idx == 2 && FriendsHost.Children.Count == 0) await LoadFriendsAsync();
            else if (idx == 3 && VideosHost.Children.Count == 0) await LoadVideosAsync("");
            else if (idx == 4 && PhotosHost.Children.Count == 0) await LoadPhotosAndAlbumsAsync(0);
            else if (idx == 5 && GroupsHost.Children.Count == 0) await LoadGroupsAsync("");
            else if (idx == 6 && DocsHost.Children.Count == 0) await LoadDocsAsync();
            else if (idx == 7 && FaveHost.Children.Count == 0) await LoadFaveAsync();
            else if (idx == 8 && AlertsHost.Children.Count == 0) await LoadAlertsAsync();
        }

        private async void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!_api.HasToken) { MainPivot.SelectedIndex = 10; return; }
            int idx = MainPivot.SelectedIndex;
            if (idx == 0) await LoadFeedAsync(false);
            else if (idx == 1) await LoadMessagesAsync();
            else if (idx == 2) await LoadFriendsAsync();
            else if (idx == 3) await LoadVideosAsync(VideoSearchBox.Text);
            else if (idx == 4) await LoadPhotosAndAlbumsAsync(0);
            else if (idx == 5) await LoadGroupsAsync(GroupSearchBox.Text);
            else if (idx == 6) await LoadDocsAsync();
            else if (idx == 7) await LoadFaveAsync();
            else if (idx == 8) await LoadAlertsAsync();
            else if (idx == 9 && !string.IsNullOrWhiteSpace(GlobalSearchBox.Text)) await RunGlobalSearchAsync(GlobalSearchBox.Text);
        }

        private async Task LoadFeedAsync(bool append)
        {
            BusyRing.IsActive = true;
            try
            {
                if (!append) { _feedNextFrom = ""; FeedHost.Children.Clear(); }
                try
                {
                    Tuple<List<VkPost>, string> res = await _api.GetNewsfeedAsync(_feedNextFrom, 20);
                    _feedNextFrom = res.Item2;
                    foreach (VkPost p in res.Item1) FeedHost.Children.Add(BuildPostBlock(p));
                    LoadMoreFeedBtn.Visibility = string.IsNullOrWhiteSpace(_feedNextFrom) ? Visibility.Collapsed : Visibility.Visible;
                    Log("Loaded " + res.Item1.Count + " feed posts.");
                }
                catch (Exception feedEx)
                {
                    if (!append && feedEx.Message != null && (feedEx.Message.Contains("error 15") || feedEx.Message.Contains("Access denied")))
                    {
                        Log("newsfeed.get blocked (error 15); loading wall.get fallback...");
                        _feedNextFrom = "";
                        List<VkPost> wallPosts = await _api.GetAggregatedWallFeedAsync(6, 4);
                        foreach (VkPost p in wallPosts) FeedHost.Children.Add(BuildPostBlock(p));
                        LoadMoreFeedBtn.Visibility = Visibility.Collapsed;
                        Log("Feed fallback: loaded " + wallPosts.Count + " posts from communities & friends.");
                        if (wallPosts.Count == 0) ShowToast("No wall posts returned.");
                    }
                    else
                    {
                        throw;
                    }
                }
            }
            catch (Exception ex) { Log("Feed err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private UIElement BuildPostBlock(VkPost p)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            sp.Children.Add(new TextBlock { Text = p.AuthorName, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = FormatUnix(p.DateUnix), FontSize = 11, Foreground = SubBrush, Margin = new Thickness(0, 1, 0, 6) });

            if (!string.IsNullOrWhiteSpace(p.Text))
            {
                sp.Children.Add(new TextBlock { Text = p.Text, FontSize = 14, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            }
            if (p.PhotoUrls.Count > 0)
            {
                string firstUrl = p.PhotoUrls[0];
                Image img = new Image { Source = new BitmapImage(new Uri(firstUrl)), Stretch = Stretch.Uniform, MaxHeight = 320, HorizontalAlignment = HorizontalAlignment.Left };
                Button imgBtn = new Button { Content = img, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 8) };
                imgBtn.Click += (s, ev) => OpenPhotoViewer(firstUrl);
                sp.Children.Add(imgBtn);
            }
            if (!string.IsNullOrWhiteSpace(p.VideoTitle))
            {
                Button vBtn = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8), Content = new TextBlock { Text = "\uE768  " + p.VideoTitle, FontSize = 12, Foreground = WhiteBrush } };
                vBtn.Click += async (s, ev) => { if (!string.IsNullOrWhiteSpace(p.VideoPlayerUrl)) await Launcher.LaunchUriAsync(new Uri(p.VideoPlayerUrl)); };
                sp.Children.Add(vBtn);
            }

            StackPanel bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 10) };

            TextBlock likeIcon = new TextBlock { Text = p.UserLiked ? "\uEB52" : "\uEB51", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = p.UserLiked ? RedBrush : SubBrush, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock likeCountTxt = new TextBlock { Text = p.LikesCount.ToString(), FontSize = 13, Foreground = p.UserLiked ? RedBrush : SubBrush, VerticalAlignment = VerticalAlignment.Center };
            StackPanel likeSp = new StackPanel { Orientation = Orientation.Horizontal };
            likeSp.Children.Add(likeIcon);
            likeSp.Children.Add(likeCountTxt);
            Button likeBtn = new Button { Content = likeSp, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0, 4, 16, 4) };
            likeBtn.Click += async (s, ev) =>
            {
                try
                {
                    await _api.ToggleLikeAsync(p);
                    likeIcon.Text = p.UserLiked ? "\uEB52" : "\uEB51";
                    likeIcon.Foreground = p.UserLiked ? RedBrush : SubBrush;
                    likeCountTxt.Text = p.LikesCount.ToString();
                    likeCountTxt.Foreground = p.UserLiked ? RedBrush : SubBrush;
                }
                catch (Exception ex) { ShowToast(ex.Message); }
            };
            bar.Children.Add(likeBtn);

            StackPanel cmtSp = new StackPanel { Orientation = Orientation.Horizontal };
            cmtSp.Children.Add(new TextBlock { Text = "\uE8BD", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = SubBrush, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            cmtSp.Children.Add(new TextBlock { Text = p.CommentsCount.ToString(), FontSize = 13, Foreground = SubBrush, VerticalAlignment = VerticalAlignment.Center });
            Button cmtBtn = new Button { Content = cmtSp, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0, 4, 16, 4) };
            cmtBtn.Click += async (s, ev) => await OpenCommentsOverlayAsync(p);
            bar.Children.Add(cmtBtn);

            StackPanel repSp = new StackPanel { Orientation = Orientation.Horizontal };
            repSp.Children.Add(new TextBlock { Text = "\uE8EB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = SubBrush, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            repSp.Children.Add(new TextBlock { Text = p.RepostsCount.ToString(), FontSize = 13, Foreground = SubBrush, VerticalAlignment = VerticalAlignment.Center });
            Button repBtn = new Button { Content = repSp, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0, 4, 16, 4) };
            repBtn.Click += async (s, ev) =>
            {
                try { int rc = await _api.RepostAsync(p, ""); ShowToast("Reposted (" + rc + ")"); }
                catch (Exception ex) { ShowToast(ex.Message); }
            };
            bar.Children.Add(repBtn);

            Button favBtn = new Button { Content = new TextBlock { Text = "\uE734", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = SubBrush }, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0, 4, 12, 4) };
            favBtn.Click += async (s, ev) =>
            {
                try { await _api.AddPostToFaveAsync(p.OwnerId, p.PostId); ShowToast("Saved to bookmarks"); }
                catch (Exception ex) { ShowToast(ex.Message); }
            };
            bar.Children.Add(favBtn);

            sp.Children.Add(bar);
            sp.Children.Add(new Border { Height = 1, Background = LineBrush });
            return sp;
        }

        private async Task OpenCommentsOverlayAsync(VkPost p)
        {
            _commentOwnerId = p.OwnerId;
            _commentPostId = p.PostId;
            DetailTitleTxt.Text = "comments (" + p.CommentsCount + ")";
            DetailHost.Children.Clear();
            CommentInputBar.Visibility = Visibility.Visible;
            DetailOverlay.Visibility = Visibility.Visible;
            BusyRing.IsActive = true;
            try
            {
                List<VkComment> list = await _api.GetCommentsAsync(p.OwnerId, p.PostId, 40);
                if (list.Count == 0) DetailHost.Children.Add(new TextBlock { Text = "No comments yet.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                foreach (VkComment c in list)
                {
                    StackPanel row = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
                    row.Children.Add(new TextBlock { Text = c.AuthorName + "  " + FormatUnix(c.DateUnix), FontSize = 12, Foreground = AccentBrush });
                    row.Children.Add(new TextBlock { Text = c.Text, FontSize = 14, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
                    row.Children.Add(new Border { Height = 1, Background = LineBrush });
                    DetailHost.Children.Add(row);
                }
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async void SendCommentBtn_Click(object sender, RoutedEventArgs e)
        {
            string txt = CommentInputBox.Text != null ? CommentInputBox.Text.Trim() : "";
            if (string.IsNullOrWhiteSpace(txt) || _commentPostId == 0) return;
            CommentInputBox.Text = "";
            try
            {
                await _api.CreateCommentAsync(_commentOwnerId, _commentPostId, txt);
                ShowToast("Comment posted");
                VkPost stub = new VkPost { OwnerId = _commentOwnerId, PostId = _commentPostId };
                await OpenCommentsOverlayAsync(stub);
            }
            catch (Exception ex) { ShowToast(ex.Message); }
        }

        private void CloseDetailBtn_Click(object sender, RoutedEventArgs e) { DetailOverlay.Visibility = Visibility.Collapsed; }

        private async void LoadMoreFeedBtn_Click(object sender, RoutedEventArgs e) { await LoadFeedAsync(true); }

        private async Task LoadMessagesAsync()
        {
            BusyRing.IsActive = true;
            try
            {
                MessagesHost.Children.Clear();
                List<VkConversation> convs = await _api.GetConversationsAsync(35);
                foreach (VkConversation c in convs)
                {
                    Grid g = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    StackPanel left = new StackPanel();
                    left.Children.Add(new TextBlock { Text = c.Title + (c.IsOnline ? "  •" : ""), FontSize = 17, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                    left.Children.Add(new TextBlock { Text = c.LastText, FontSize = 13, Foreground = SubBrush, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
                    Grid.SetColumn(left, 0);
                    g.Children.Add(left);

                    StackPanel right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    right.Children.Add(new TextBlock { Text = FormatUnix(c.LastDateUnix), FontSize = 11, Foreground = SubBrush, HorizontalAlignment = HorizontalAlignment.Right });
                    if (c.UnreadCount > 0)
                    {
                        right.Children.Add(new Border { Background = AccentBrush, Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, Child = new TextBlock { Text = c.UnreadCount.ToString(), FontSize = 11, Foreground = WhiteBrush } });
                    }
                    Grid.SetColumn(right, 1);
                    g.Children.Add(right);

                    StackPanel wrap = new StackPanel();
                    Button btn = new Button { Content = g, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0, 4, 0, 4) };
                    btn.Click += async (s, ev) => await OpenChatAsync(c.PeerId, c.Title);
                    wrap.Children.Add(btn);
                    wrap.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 4, 0, 4) });
                    MessagesHost.Children.Add(wrap);
                }
                Log("Loaded " + convs.Count + " conversations.");
            }
            catch (Exception ex) { Log("Messages err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async Task OpenChatAsync(long peerId, string title)
        {
            _activePeerId = peerId;
            ChatTitleTxt.Text = title;
            ChatOverlay.Visibility = Visibility.Visible;
            await ReloadActiveChatAsync();
            try { await _api.MarkAsReadAsync(peerId); } catch { }
        }

        private async Task ReloadActiveChatAsync()
        {
            if (_activePeerId == 0) return;
            BusyRing.IsActive = true;
            try
            {
                ChatMessagesHost.Children.Clear();
                List<VkMessage> msgs = await _api.GetHistoryAsync(_activePeerId, 40);
                foreach (VkMessage m in msgs)
                {
                    Border bubble = new Border
                    {
                        Background = m.IsOutgoing ? AccentBrush : new SolidColorBrush(Color.FromArgb(255, 22, 22, 22)),
                        Padding = new Thickness(12, 8, 12, 8),
                        Margin = m.IsOutgoing ? new Thickness(48, 0, 0, 8) : new Thickness(0, 0, 48, 8),
                        HorizontalAlignment = m.IsOutgoing ? HorizontalAlignment.Right : HorizontalAlignment.Left
                    };
                    StackPanel sp = new StackPanel();
                    string body = string.IsNullOrWhiteSpace(m.Text) ? m.AttachmentSummary : (string.IsNullOrWhiteSpace(m.AttachmentSummary) ? m.Text : m.Text + "\n" + m.AttachmentSummary);
                    sp.Children.Add(new TextBlock { Text = body, FontSize = 14, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap });
                    sp.Children.Add(new TextBlock { Text = FormatUnix(m.DateUnix), FontSize = 10, Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) });
                    bubble.Child = sp;
                    ChatMessagesHost.Children.Add(bubble);
                }
                ChatScroll.UpdateLayout();
                ChatScroll.ChangeView(null, ChatScroll.ScrollableHeight, null);
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async void SendChatBtn_Click(object sender, RoutedEventArgs e)
        {
            string txt = ChatInputBox.Text != null ? ChatInputBox.Text.Trim() : "";
            if (string.IsNullOrWhiteSpace(txt) || _activePeerId == 0) return;
            ChatInputBox.Text = "";
            try { await _api.SendMessageAsync(_activePeerId, txt); await ReloadActiveChatAsync(); }
            catch (Exception ex) { ShowToast(ex.Message); }
        }

        private void CloseChatBtn_Click(object sender, RoutedEventArgs e) { ChatOverlay.Visibility = Visibility.Collapsed; }
        private async void ReloadChatBtn_Click(object sender, RoutedEventArgs e) { await ReloadActiveChatAsync(); }

        private async void FriendsFilter_Click(object sender, RoutedEventArgs e)
        {
            Button b = sender as Button;
            _friendsMode = b != null && b.Tag != null ? b.Tag.ToString() : "all";
            FriendsAllBtn.Background = _friendsMode == "all" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            FriendsOnlineBtn.Background = _friendsMode == "online" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            FriendsReqBtn.Background = _friendsMode == "requests" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            await LoadFriendsAsync();
        }

        private async Task LoadFriendsAsync()
        {
            BusyRing.IsActive = true;
            try
            {
                FriendsHost.Children.Clear();
                if (_friendsMode == "requests")
                {
                    List<VkUser> reqs = await _api.GetFriendRequestsAsync(30);
                    if (reqs.Count == 0) FriendsHost.Children.Add(new TextBlock { Text = "No incoming friend requests.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                    foreach (VkUser u in reqs)
                    {
                        Grid g = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        StackPanel info = new StackPanel();
                        info.Children.Add(new TextBlock { Text = u.Name, FontSize = 16, FontWeight = FontWeights.Light, Foreground = WhiteBrush });
                        info.Children.Add(new TextBlock { Text = u.City, FontSize = 12, Foreground = SubBrush });
                        Grid.SetColumn(info, 0);
                        g.Children.Add(info);

                        Button acc = new Button { Background = AccentBrush, BorderThickness = new Thickness(0), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 0, 0), Content = new TextBlock { Text = "accept", FontSize = 12, Foreground = WhiteBrush } };
                        acc.Click += async (s, ev) => { try { await _api.AcceptFriendAsync(u.Id); ShowToast("Accepted " + u.Name); await LoadFriendsAsync(); } catch (Exception ex) { ShowToast(ex.Message); } };
                        Grid.SetColumn(acc, 1);
                        g.Children.Add(acc);

                        Button dec = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = RedBrush, BorderThickness = new Thickness(2), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0), Content = new TextBlock { Text = "ignore", FontSize = 12, Foreground = RedBrush } };
                        dec.Click += async (s, ev) => { try { await _api.DeclineFriendAsync(u.Id); ShowToast("Declined"); await LoadFriendsAsync(); } catch (Exception ex) { ShowToast(ex.Message); } };
                        Grid.SetColumn(dec, 2);
                        g.Children.Add(dec);

                        FriendsHost.Children.Add(g);
                        FriendsHost.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 0, 0, 10) });
                    }
                    return;
                }

                _cachedFriends = await _api.GetFriendsAsync(80);
                IEnumerable<VkUser> list = _friendsMode == "online" ? _cachedFriends.Where(x => x.IsOnline) : _cachedFriends;
                foreach (VkUser u in list) FriendsHost.Children.Add(BuildUserRow(u));
                Log("Loaded " + _cachedFriends.Count + " friends.");
            }
            catch (Exception ex) { Log("Friends err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private UIElement BuildUserRow(VkUser u)
        {
            StackPanel wrap = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel();
            left.Children.Add(new TextBlock { Text = u.Name, FontSize = 17, FontWeight = FontWeights.Light, Foreground = WhiteBrush });
            string sub = (u.IsOnline ? "online" : "offline") + (string.IsNullOrWhiteSpace(u.City) ? "" : "  •  " + u.City);
            left.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = u.IsOnline ? GreenBrush : SubBrush });
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            Button msgBtn = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(10, 6, 4, 6), Content = new TextBlock { Text = "\uE8BD", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 18, Foreground = AccentBrush } };
            msgBtn.Click += async (s, ev) => await OpenChatAsync(u.Id, u.Name);
            Grid.SetColumn(msgBtn, 1);
            g.Children.Add(msgBtn);

            wrap.Children.Add(g);
            wrap.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 8, 0, 0) });
            return wrap;
        }

        private async void VideoSearchBtn_Click(object sender, RoutedEventArgs e) { await LoadVideosAsync(VideoSearchBox.Text); }

        private async Task LoadVideosAsync(string query)
        {
            BusyRing.IsActive = true;
            try
            {
                VideosHost.Children.Clear();
                List<VkVideo> vids = await _api.GetVideosAsync(query, 25);
                foreach (VkVideo v in vids)
                {
                    StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
                    if (!string.IsNullOrWhiteSpace(v.ThumbUrl))
                    {
                        sp.Children.Add(new Image { Source = new BitmapImage(new Uri(v.ThumbUrl)), Stretch = Stretch.UniformToFill, Height = 170, Margin = new Thickness(0, 0, 0, 6) });
                    }
                    sp.Children.Add(new TextBlock { Text = v.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap });
                    TimeSpan ts = TimeSpan.FromSeconds(v.DurationSec);
                    sp.Children.Add(new TextBlock { Text = ts.ToString(@"m\:ss") + "  •  " + v.Views + " views", FontSize = 12, Foreground = SubBrush, Margin = new Thickness(0, 2, 0, 0) });

                    Button btn = new Button { Content = sp, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0) };
                    btn.Click += async (s, ev) => await OpenVideoAsync(v);
                    VideosHost.Children.Add(btn);
                    VideosHost.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 0, 0, 12) });
                }
                Log("Loaded " + vids.Count + " videos.");
            }
            catch (Exception ex) { Log("Videos err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async Task OpenVideoAsync(VkVideo v)
        {
            _activeVideoFallbackUrl = string.IsNullOrWhiteSpace(v.PlayerUrl) ? ("https://vk.com/video" + v.OwnerId + "_" + v.VideoId) : v.PlayerUrl;
            if (!string.IsNullOrWhiteSpace(v.DirectMp4Url))
            {
                VideoTitleTxt.Text = v.Title;
                VideoPlayer.Source = new Uri(v.DirectMp4Url);
                VideoOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                await Launcher.LaunchUriAsync(new Uri(_activeVideoFallbackUrl));
            }
        }

        private void CloseVideo() { VideoPlayer.Stop(); VideoPlayer.Source = null; VideoOverlay.Visibility = Visibility.Collapsed; }
        private void CloseVideoBtn_Click(object sender, RoutedEventArgs e) { CloseVideo(); }
        private async void OpenVideoBrowserBtn_Click(object sender, RoutedEventArgs e) { if (!string.IsNullOrWhiteSpace(_activeVideoFallbackUrl)) await Launcher.LaunchUriAsync(new Uri(_activeVideoFallbackUrl)); }

        private async Task LoadPhotosAndAlbumsAsync(long albumId)
        {
            BusyRing.IsActive = true;
            try
            {
                if (AlbumsHost.Children.Count == 0)
                {
                    List<VkAlbum> albums = await _api.GetPhotoAlbumsAsync(15);
                    Button allBtn = new Button { Background = AccentBrush, BorderThickness = new Thickness(0), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0), Content = new TextBlock { Text = "all photos", FontSize = 12, Foreground = WhiteBrush } };
                    allBtn.Click += async (s, ev) => await LoadPhotosAndAlbumsAsync(0);
                    AlbumsHost.Children.Add(allBtn);
                    foreach (VkAlbum a in albums)
                    {
                        Button ab = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = LineBrush, BorderThickness = new Thickness(2), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0), Content = new TextBlock { Text = a.Title + " (" + a.Size + ")", FontSize = 12, Foreground = WhiteBrush } };
                        ab.Click += async (s, ev) => await LoadPhotosAndAlbumsAsync(a.Id);
                        AlbumsHost.Children.Add(ab);
                    }
                }

                PhotosHost.Children.Clear();
                List<VkPhoto> photos = await _api.GetPhotosAsync(albumId, 40);
                for (int i = 0; i < photos.Count; i += 2)
                {
                    Grid row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.Children.Add(BuildPhotoTile(photos[i], 0));
                    if (i + 1 < photos.Count) row.Children.Add(BuildPhotoTile(photos[i + 1], 2));
                    PhotosHost.Children.Add(row);
                }
                Log("Loaded " + photos.Count + " photos.");
            }
            catch (Exception ex) { Log("Photos err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private UIElement BuildPhotoTile(VkPhoto ph, int col)
        {
            Button btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Color.FromArgb(255, 16, 16, 16)),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Height = 150,
                Content = new Image { Source = new BitmapImage(new Uri(ph.ThumbUrl)), Stretch = Stretch.UniformToFill }
            };
            btn.Click += (s, ev) => OpenPhotoViewer(ph.FullUrl);
            Grid.SetColumn(btn, col);
            return btn;
        }

        private void OpenPhotoViewer(string url)
        {
            _activePhotoUrl = url;
            PhotoFullImg.Source = new BitmapImage(new Uri(url));
            PhotoZoomScroll.ChangeView(0, 0, 1.0f);
            PhotoOverlay.Visibility = Visibility.Visible;
        }

        private void ClosePhotoBtn_Click(object sender, RoutedEventArgs e) { PhotoOverlay.Visibility = Visibility.Collapsed; }

        private async void SavePhotoBtn_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_activePhotoUrl)) return;
            try
            {
                byte[] bytes = await _api.DownloadBytesAsync(_activePhotoUrl);
                FileSavePicker picker = new FileSavePicker { SuggestedFileName = "VK_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") };
                picker.FileTypeChoices.Add("JPEG Image", new List<string> { ".jpg" });
                StorageFile file = await picker.PickSaveFileAsync();
                if (file != null) { await FileIO.WriteBytesAsync(file, bytes); ShowToast("Saved to phone"); }
            }
            catch (Exception ex) { ShowToast(ex.Message); }
        }

        private async void GroupSearchBtn_Click(object sender, RoutedEventArgs e) { await LoadGroupsAsync(GroupSearchBox.Text); }

        private async Task LoadGroupsAsync(string query)
        {
            BusyRing.IsActive = true;
            try
            {
                GroupsHost.Children.Clear();
                List<VkGroup> groups = await _api.GetGroupsAsync(query, 35);
                foreach (VkGroup g in groups)
                {
                    Grid row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    Button openWall = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
                    StackPanel sp = new StackPanel();
                    sp.Children.Add(new TextBlock { Text = g.Name, FontSize = 17, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                    sp.Children.Add(new TextBlock { Text = "@" + g.ScreenName + (g.MembersCount > 0 ? "  •  " + g.MembersCount + " members" : ""), FontSize = 12, Foreground = SubBrush });
                    openWall.Content = sp;
                    openWall.Click += async (s, ev) => await OpenGroupWallAsync(g);
                    Grid.SetColumn(openWall, 0);
                    row.Children.Add(openWall);

                    Button joinBtn = new Button { Background = g.IsMember ? new SolidColorBrush(Colors.Transparent) : AccentBrush, BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(12, 5, 12, 5), VerticalAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = g.IsMember ? "joined" : "join", FontSize = 11, Foreground = WhiteBrush } };
                    joinBtn.Click += async (s, ev) =>
                    {
                        try
                        {
                            await _api.ToggleGroupMembershipAsync(g);
                            ((TextBlock)joinBtn.Content).Text = g.IsMember ? "joined" : "join";
                            joinBtn.Background = g.IsMember ? new SolidColorBrush(Colors.Transparent) : AccentBrush;
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                    };
                    Grid.SetColumn(joinBtn, 1);
                    row.Children.Add(joinBtn);

                    GroupsHost.Children.Add(row);
                    GroupsHost.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 0, 0, 10) });
                }
                Log("Loaded " + groups.Count + " communities.");
            }
            catch (Exception ex) { Log("Groups err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async Task OpenGroupWallAsync(VkGroup g)
        {
            DetailTitleTxt.Text = g.Name;
            DetailHost.Children.Clear();
            CommentInputBar.Visibility = Visibility.Collapsed;
            DetailOverlay.Visibility = Visibility.Visible;
            BusyRing.IsActive = true;
            try
            {
                List<VkPost> posts = await _api.GetWallAsync(-g.Id, 20);
                foreach (VkPost p in posts) DetailHost.Children.Add(BuildPostBlock(p));
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async Task LoadDocsAsync()
        {
            BusyRing.IsActive = true;
            try
            {
                DocsHost.Children.Clear();
                List<VkDoc> docs = await _api.GetDocsAsync(40);
                if (docs.Count == 0) DocsHost.Children.Add(new TextBlock { Text = "No documents found.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                foreach (VkDoc d in docs)
                {
                    Grid row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    Border extBadge = new Border { Background = AccentBrush, Width = 44, Height = 38, Margin = new Thickness(0, 0, 12, 0), Child = new TextBlock { Text = (d.Ext ?? "doc").ToUpper(), FontSize = 10, FontWeight = FontWeights.Bold, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                    Grid.SetColumn(extBadge, 0);
                    row.Children.Add(extBadge);

                    StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    info.Children.Add(new TextBlock { Text = d.Title, FontSize = 15, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                    info.Children.Add(new TextBlock { Text = FormatBytes(d.SizeBytes) + "  •  " + FormatUnix(d.DateUnix), FontSize = 11, Foreground = SubBrush });
                    Grid.SetColumn(info, 1);
                    row.Children.Add(info);

                    Button dlBtn = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(10, 6, 4, 6), Content = new TextBlock { Text = "\uE74E", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 18, Foreground = AccentBrush } };
                    dlBtn.Click += async (s, ev) =>
                    {
                        try
                        {
                            if (string.IsNullOrWhiteSpace(d.Url)) return;
                            ShowToast("Downloading " + d.Title + "...");
                            byte[] bytes = await _api.DownloadBytesAsync(d.Url);
                            string ext = string.IsNullOrWhiteSpace(d.Ext) ? ".bin" : ("." + d.Ext.TrimStart('.'));
                            FileSavePicker picker = new FileSavePicker { SuggestedFileName = d.Title };
                            picker.FileTypeChoices.Add("VK Document", new List<string> { ext });
                            StorageFile f = await picker.PickSaveFileAsync();
                            if (f != null) { await FileIO.WriteBytesAsync(f, bytes); ShowToast("Saved " + f.Name); }
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                    };
                    Grid.SetColumn(dlBtn, 2);
                    row.Children.Add(dlBtn);

                    DocsHost.Children.Add(row);
                    DocsHost.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 0, 0, 10) });
                }
                Log("Loaded " + docs.Count + " documents.");
            }
            catch (Exception ex) { Log("Docs err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async Task LoadFaveAsync()
        {
            BusyRing.IsActive = true;
            try
            {
                FaveHost.Children.Clear();
                List<VkPost> posts = await _api.GetFavePostsAsync(25);
                if (posts.Count == 0) FaveHost.Children.Add(new TextBlock { Text = "No bookmarked posts.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                foreach (VkPost p in posts) FaveHost.Children.Add(BuildPostBlock(p));
                Log("Loaded " + posts.Count + " bookmarks.");
            }
            catch (Exception ex) { Log("Fave err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async Task LoadAlertsAsync()
        {
            BusyRing.IsActive = true;
            try
            {
                AlertsHost.Children.Clear();
                List<VkNotification> alerts = await _api.GetNotificationsAsync(30);
                if (alerts.Count == 0) AlertsHost.Children.Add(new TextBlock { Text = "No recent alerts.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                foreach (VkNotification a in alerts)
                {
                    StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
                    sp.Children.Add(new TextBlock { Text = a.Type.ToUpper(), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush });
                    sp.Children.Add(new TextBlock { Text = a.Summary, FontSize = 14, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
                    sp.Children.Add(new TextBlock { Text = FormatUnix(a.DateUnix), FontSize = 11, Foreground = SubBrush, Margin = new Thickness(0, 0, 0, 8) });
                    sp.Children.Add(new Border { Height = 1, Background = LineBrush });
                    AlertsHost.Children.Add(sp);
                }
                Log("Loaded " + alerts.Count + " alerts.");
            }
            catch (Exception ex) { Log("Alerts err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async void GlobalSearchBtn_Click(object sender, RoutedEventArgs e) { await RunGlobalSearchAsync(GlobalSearchBox.Text); }

        private async Task RunGlobalSearchAsync(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            BusyRing.IsActive = true;
            try
            {
                SearchHost.Children.Clear();
                List<VkUser> users = await _api.SearchUsersAsync(query, 6);
                if (users.Count > 0)
                {
                    SearchHost.Children.Add(new TextBlock { Text = "PEOPLE", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) });
                    foreach (VkUser u in users) SearchHost.Children.Add(BuildUserRow(u));
                }
                List<VkPost> posts = await _api.SearchPostsAsync(query, 15);
                if (posts.Count > 0)
                {
                    SearchHost.Children.Add(new TextBlock { Text = "POSTS", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 12, 0, 8) });
                    foreach (VkPost p in posts) SearchHost.Children.Add(BuildPostBlock(p));
                }
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private void OpenComposerBtn_Click(object sender, RoutedEventArgs e) { ComposerBox.Text = ""; ComposerOverlay.Visibility = Visibility.Visible; }
        private void CloseComposerBtn_Click(object sender, RoutedEventArgs e) { ComposerOverlay.Visibility = Visibility.Collapsed; }

        private async void PublishPostBtn_Click(object sender, RoutedEventArgs e)
        {
            string msg = ComposerBox.Text != null ? ComposerBox.Text.Trim() : "";
            if (string.IsNullOrWhiteSpace(msg)) return;
            ComposerOverlay.Visibility = Visibility.Collapsed;
            BusyRing.IsActive = true;
            try { await _api.CreateWallPostAsync(msg); ShowToast("Published to VK wall"); await LoadFeedAsync(false); }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private void JumpSearchBtn_Click(object sender, RoutedEventArgs e) { MainPivot.SelectedIndex = 9; }
        private void JumpSettingsBtn_Click(object sender, RoutedEventArgs e) { MainPivot.SelectedIndex = 10; }

        private async void OpenVkOAuthBtn_Click(object sender, RoutedEventArgs e)
        {
            string cid = AppIdBox.Text != null ? AppIdBox.Text.Trim() : "6121396";
            _storage.Settings.CustomAppId = cid;
            await _storage.SaveAsync();
            await Launcher.LaunchUriAsync(new Uri(_api.BuildOAuthUrl(cid)));
        }

        private async void SaveTokenBtn_Click(object sender, RoutedEventArgs e)
        {
            string token = VkApiService.ExtractTokenFromInput(TokenBox.Text);
            if (string.IsNullOrWhiteSpace(token)) { ShowToast("Paste a VK redirect URL or token first."); return; }
            BusyRing.IsActive = true;
            try
            {
                _api.SetToken(token);
                VkUser me = await _api.GetCurrentUserAsync();
                _storage.Settings.AccessToken = token;
                _storage.Settings.UserId = me.Id.ToString();
                _storage.Settings.UserName = me.Name;
                _storage.Settings.UserStatus = me.Status ?? "";
                _storage.Settings.CustomAppId = AppIdBox.Text != null ? AppIdBox.Text.Trim() : "6121396";
                await _storage.SaveAsync();
                TokenBox.Text = "";
                StatusTextBox.Text = me.Status ?? "";
                HeaderUserTxt.Text = me.Name;
                AccountStatusTxt.Text = "Signed in as " + me.Name;
                ShowToast("Connected to VK!");
                MainPivot.SelectedIndex = 0;
                await LoadFeedAsync(false);
            }
            catch (Exception ex) { _api.SetToken(""); Log("Auth err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async void UpdateStatusBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!_api.HasToken) { ShowToast("Sign in first."); return; }
            try
            {
                string st = StatusTextBox.Text ?? "";
                await _api.SetStatusAsync(st);
                _storage.Settings.UserStatus = st;
                await _storage.SaveAsync();
                ShowToast("VK status updated");
            }
            catch (Exception ex) { ShowToast(ex.Message); }
        }

        private async void SignOutBtn_Click(object sender, RoutedEventArgs e)
        {
            _api.SetToken("");
            _storage.Settings.AccessToken = "";
            _storage.Settings.UserId = "";
            _storage.Settings.UserName = "";
            await _storage.SaveAsync();
            HeaderUserTxt.Text = "";
            AccountStatusTxt.Text = "Not signed in.";
            FeedHost.Children.Clear();
            MessagesHost.Children.Clear();
            FriendsHost.Children.Clear();
            ShowToast("Signed out.");
        }

        private void CopyConsoleBtn_Click(object sender, RoutedEventArgs e)
        {
            DataPackage dp = new DataPackage();
            dp.SetText(ConsoleTxt.Text);
            Clipboard.SetContent(dp);
            ShowToast("Console copied");
        }
    }
}
