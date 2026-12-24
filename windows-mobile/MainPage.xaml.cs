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
using Windows.Media.Streaming.Adaptive;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.StartScreen;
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
        private string _feedMode = "all";
        private string _videoFilterMode = "all";
        private VkGroup _activeWallGroup = null;
        private string _pendingValidationSid = "";
        private string _pendingCaptchaSid = "";
        private List<VkUser> _cachedFriends = new List<VkUser>();
        private Dictionary<string, string> _currentVideoStreams = new Dictionary<string, string>();
        private List<string> _currentVideoQualityOrder = new List<string>();
        private int _currentVideoQualityIdx = 0;
        private bool _suppressQualityEvent = false;
        private List<VkAudio> _audioPlaylist = new List<VkAudio>();
        private int _audioIndex = -1;
        private bool _isAudioPlaying = false;

        private static readonly SolidColorBrush AccentBrush = new SolidColorBrush(Color.FromArgb(255, 0, 119, 255));
        private readonly SolidColorBrush WhiteBrush = new SolidColorBrush(Colors.White);
        private static readonly SolidColorBrush SubBrush = new SolidColorBrush(Color.FromArgb(255, 145, 145, 145));
        private readonly SolidColorBrush LineBrush = new SolidColorBrush(Color.FromArgb(255, 32, 32, 32));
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
            ApplyTheme(_storage.Settings.LightTheme);
            RefreshPrivacyButtons();
            MutedKeywordsBox.Text = _storage.Settings.MutedKeywords ?? "";
            PinSetBox.Text = _storage.Settings.PinCode ?? "";
            RenderSavedAccounts();
            if (!string.IsNullOrWhiteSpace(_storage.Settings.PinCode))
            {
                PinUnlockBox.Password = "";
                PinOverlay.Visibility = Visibility.Visible;
            }
            AppIdBox.Text = string.IsNullOrWhiteSpace(_storage.Settings.CustomAppId) ? "4083558" : _storage.Settings.CustomAppId;
            StatusTextBox.Text = _storage.Settings.UserStatus ?? "";
            if (!string.IsNullOrWhiteSpace(_storage.Settings.AccessToken))
            {
                _api.SetToken(_storage.Settings.AccessToken);
                HeaderUserTxt.Text = _storage.Settings.UserName ?? "";
                AccountStatusTxt.Text = "Signed in as " + (_storage.Settings.UserName ?? "VK User");
                Log("Metro VK v0.0.2.18 ready.");
                await LoadActivePivotAsync();
                if (!_storage.Settings.InvisibleMode)
                {
                    try { await _api.SetOnlineAsync(); } catch { }
                }
            }
            else
            {
                Log("Metro VK v0.0.2.18 ready. Sign in on settings.");
                MainPivot.SelectedIndex = 11;
            }
        }

        private void Page_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Native auto-rotation handled by Windows 10 Mobile
        }

        private void MainPage_BackRequested(object sender, BackRequestedEventArgs e)
        {
            if (AuthWebOverlay.Visibility == Visibility.Visible) { CloseAuthWeb(); e.Handled = true; return; }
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
            PivotItem pi = MainPivot.SelectedItem as PivotItem;
            string hdr = pi != null && pi.Header != null ? pi.Header.ToString().ToUpper() : "FEED";
            HeaderSectionTxt.Text = "METRO VK • " + hdr;
            if (_api.HasToken) await LoadActivePivotAsync();
        }

        private async Task LoadActivePivotAsync()
        {
            int idx = MainPivot.SelectedIndex;
            if (idx == 0 && FeedHost.Children.Count == 0) await LoadFeedAsync(false);
            else if (idx == 1 && MessagesHost.Children.Count == 0) await LoadMessagesAsync();
            else if (idx == 2 && FriendsHost.Children.Count == 0) await LoadFriendsAsync();
            else if (idx == 3 && VideosHost.Children.Count == 0) await LoadVideosAsync("");
            else if (idx == 4 && MusicHost.Children.Count == 0) await LoadMusicAsync("");
            else if (idx == 5 && PhotosHost.Children.Count == 0) await LoadPhotosAndAlbumsAsync(0);
            else if (idx == 6 && GroupsHost.Children.Count == 0) await LoadGroupsAsync("");
            else if (idx == 7 && DocsHost.Children.Count == 0) await LoadDocsAsync();
            else if (idx == 8 && FaveHost.Children.Count == 0) await LoadFaveAsync();
            else if (idx == 9 && AlertsHost.Children.Count == 0) await LoadAlertsAsync();
        }

        private async void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!_api.HasToken) { MainPivot.SelectedIndex = 11; return; }
            int idx = MainPivot.SelectedIndex;
            if (idx == 0) await LoadFeedAsync(false);
            else if (idx == 1) await LoadMessagesAsync();
            else if (idx == 2) await LoadFriendsAsync();
            else if (idx == 3) await LoadVideosAsync(VideoSearchBox.Text);
            else if (idx == 4) await LoadMusicAsync(MusicSearchBox.Text);
            else if (idx == 5) await LoadPhotosAndAlbumsAsync(0);
            else if (idx == 6) await LoadGroupsAsync(GroupSearchBox.Text);
            else if (idx == 7) await LoadDocsAsync();
            else if (idx == 8) await LoadFaveAsync();
            else if (idx == 9) await LoadAlertsAsync();
            else if (idx == 10 && !string.IsNullOrWhiteSpace(GlobalSearchBox.Text)) await RunGlobalSearchAsync(GlobalSearchBox.Text);
        }

        private async Task LoadFeedAsync(bool append)
        {
            BusyRing.IsActive = true;
            try
            {
                if (!append) { _feedNextFrom = ""; FeedHost.Children.Clear(); }
                try
                {
                    Tuple<List<VkPost>, string> res = await _api.GetNewsfeedByModeAsync(_feedMode, _feedNextFrom, 20);
                    _feedNextFrom = res.Item2;
                    foreach (VkPost p in res.Item1) { if (!ShouldFilterPost(p)) FeedHost.Children.Add(BuildPostBlock(p)); }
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
                        foreach (VkPost p in wallPosts) { if (!ShouldFilterPost(p)) FeedHost.Children.Add(BuildPostBlock(p)); }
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
            string cleanAuthor = VkApiService.CleanVkMarkup(p.AuthorName);
            Grid hdrGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border av = BuildAvatar(p.AuthorPhoto, 38);
            Grid.SetColumn(av, 0);
            hdrGrid.Children.Add(av);
            StackPanel hdrTxtSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock authorTxt = new TextBlock { Text = cleanAuthor, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis };
            hdrTxtSp.Children.Add(authorTxt);
            hdrTxtSp.Children.Add(new TextBlock { Text = FormatUnix(p.DateUnix), FontSize = 11, Foreground = SubBrush, Margin = new Thickness(0, 1, 0, 0) });
            Grid.SetColumn(hdrTxtSp, 1);
            hdrGrid.Children.Add(hdrTxtSp);
            Button authorBtn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Content = hdrGrid
            };
            authorBtn.Click += async (s, ev) =>
            {
                if (p.OwnerId > 0)
                    await OpenUserProfileAsync(new VkUser { Id = p.OwnerId, Name = cleanAuthor, PhotoUrl = p.AuthorPhoto });
                else if (p.OwnerId < 0)
                    await OpenGroupWallAsync(new VkGroup { Id = -p.OwnerId, Name = cleanAuthor, PhotoUrl = p.AuthorPhoto });
            };
            sp.Children.Add(authorBtn);

            TextBlock bodyTxt = null;
            if (!string.IsNullOrWhiteSpace(p.Text))
            {
                string cleanBody = VkApiService.CleanVkMarkup(p.Text);
                bodyTxt = new TextBlock { Text = cleanBody, FontSize = 14, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
                sp.Children.Add(bodyTxt);
                if (VkApiService.HasCyrillic(cleanBody))
                {
                    Button langPill = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = LineBrush, BorderThickness = new Thickness(1), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed, Content = new TextBlock { Text = "show original", FontSize = 10, Foreground = SubBrush } };
                    sp.Children.Add(langPill);
                    AutoTranslateWithToggleAsync(bodyTxt, langPill, cleanBody);
                }
            }
            if (!string.IsNullOrWhiteSpace(p.RepostText) || !string.IsNullOrWhiteSpace(p.RepostPhotoUrl))
            {
                Border qBorder = new Border { BorderBrush = AccentBrush, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 4, 0, 4), Margin = new Thickness(0, 2, 0, 8) };
                StackPanel qSp = new StackPanel();
                string cleanRepAuthor = VkApiService.CleanVkMarkup(p.RepostAuthorName);
                Button repAuthorBtn = new Button
                {
                    Background = new SolidColorBrush(Colors.Transparent),
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(0, 0, 0, 3),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Content = new TextBlock { Text = "reposted from " + cleanRepAuthor, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush }
                };
                repAuthorBtn.Click += async (s, ev) =>
                {
                    if (p.RepostOwnerId > 0)
                        await OpenUserProfileAsync(new VkUser { Id = p.RepostOwnerId, Name = cleanRepAuthor });
                    else if (p.RepostOwnerId < 0)
                        await OpenGroupWallAsync(new VkGroup { Id = -p.RepostOwnerId, Name = cleanRepAuthor });
                };
                qSp.Children.Add(repAuthorBtn);
                if (!string.IsNullOrWhiteSpace(p.RepostText))
                {
                    string qClean = VkApiService.CleanVkMarkup(p.RepostText);
                    TextBlock qTxt = new TextBlock { Text = qClean, FontSize = 13, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
                    qSp.Children.Add(qTxt);
                    if (VkApiService.HasCyrillic(qClean)) AutoTranslateBlockAsync(qTxt, qClean);
                }
                if (!string.IsNullOrWhiteSpace(p.RepostPhotoUrl))
                {
                    string rpu = p.RepostPhotoUrl;
                    Button rImgBtn = new Button { Content = new Image { Source = new BitmapImage(new Uri(rpu)), Stretch = Stretch.Uniform, MaxHeight = 220 }, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0) };
                    rImgBtn.Click += (s, ev) => OpenPhotoViewer(rpu);
                    qSp.Children.Add(rImgBtn);
                }
                qBorder.Child = qSp;
                sp.Children.Add(qBorder);
            }
            if (p.Poll != null && p.Poll.Answers.Count > 0)
            {
                VkPoll poll = p.Poll;
                Border pollCard = new Border { BorderBrush = LineBrush, BorderThickness = new Thickness(1), Padding = new Thickness(10), Margin = new Thickness(0, 2, 0, 10) };
                StackPanel pollSp = new StackPanel();
                TextBlock qHdr = new TextBlock { Text = "POLL: " + VkApiService.CleanVkMarkup(poll.Question), FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
                pollSp.Children.Add(qHdr);
                if (VkApiService.HasCyrillic(poll.Question)) AutoTranslateBlockAsync(qHdr, "POLL: " + VkApiService.CleanVkMarkup(poll.Question));
                foreach (VkPollAnswer ans in poll.Answers)
                {
                    VkPollAnswer localAns = ans;
                    bool picked = poll.SelectedAnswerId == localAns.Id;
                    Button ansBtn = new Button
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Background = picked ? AccentBrush : new SolidColorBrush(Colors.Transparent),
                        BorderBrush = picked ? AccentBrush : LineBrush,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(10, 6, 10, 6),
                        Margin = new Thickness(0, 0, 0, 5),
                        Content = new TextBlock { Text = localAns.Text + "  (" + Math.Round(localAns.Rate) + "% • " + localAns.Votes + ")", FontSize = 12, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap }
                    };
                    ansBtn.Click += async (s, ev) =>
                    {
                        try
                        {
                            await _api.VotePollAsync(poll.OwnerId, poll.PollId, localAns.Id);
                            poll.SelectedAnswerId = localAns.Id;
                            ansBtn.Background = AccentBrush;
                            ShowToast("Vote recorded");
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                    };
                    pollSp.Children.Add(ansBtn);
                }
                pollCard.Child = pollSp;
                sp.Children.Add(pollCard);
            }
            if (VkApiService.HasCyrillic(cleanAuthor))
            {
                AutoTranslateBlockAsync(authorTxt, cleanAuthor);
            }
            if (p.PhotoUrls.Count == 1)
            {
                string firstUrl = p.PhotoUrls[0];
                Image img = new Image { Source = new BitmapImage(new Uri(firstUrl)), Stretch = Stretch.Uniform, MaxHeight = 320, HorizontalAlignment = HorizontalAlignment.Left };
                Button imgBtn = new Button { Content = img, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 8) };
                imgBtn.Click += (s, ev) => OpenPhotoViewer(firstUrl);
                sp.Children.Add(imgBtn);
            }
            else if (p.PhotoUrls.Count >= 2)
            {
                string heroUrl = p.PhotoUrls[0];
                Button heroBtn = new Button { Content = new Image { Source = new BitmapImage(new Uri(heroUrl)), Stretch = Stretch.UniformToFill, MaxHeight = 240 }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 4) };
                heroBtn.Click += (s, ev) => OpenPhotoViewer(heroUrl);
                sp.Children.Add(heroBtn);

                int extraCount = Math.Min(p.PhotoUrls.Count - 1, 3);
                Grid collageRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                for (int ci = 0; ci < extraCount; ci++)
                {
                    if (ci > 0) collageRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                    collageRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    string u = p.PhotoUrls[ci + 1];
                    Button tb = new Button { Content = new Image { Source = new BitmapImage(new Uri(u)), Stretch = Stretch.UniformToFill, Height = 105 }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0) };
                    tb.Click += (s, ev) => OpenPhotoViewer(u);
                    Grid.SetColumn(tb, ci * 2);
                    collageRow.Children.Add(tb);
                }
                sp.Children.Add(collageRow);
            }
            if (!string.IsNullOrWhiteSpace(p.VideoTitle))
            {
                StackPanel vSp = new StackPanel { Orientation = Orientation.Horizontal };
                vSp.Children.Add(new TextBlock { Text = "\uE768", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = AccentBrush, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                vSp.Children.Add(new TextBlock { Text = VkApiService.CleanVkMarkup(p.VideoTitle), FontSize = 12, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                Button vBtn = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8), Content = vSp };
                vBtn.Click += async (s, ev) => await OpenPostVideoInAppAsync(p);
                sp.Children.Add(vBtn);
            }
            if (!string.IsNullOrWhiteSpace(p.AudioTitle))
            {
                StackPanel aSp = new StackPanel { Orientation = Orientation.Horizontal };
                aSp.Children.Add(new TextBlock { Text = "\uE8D6", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = AccentBrush, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                aSp.Children.Add(new TextBlock { Text = p.AudioTitle, FontSize = 12, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                Button aBtn = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = LineBrush, BorderThickness = new Thickness(2), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8), Content = aSp };
                aBtn.Click += async (s, ev) =>
                {
                    await PlayPostAudioAsync(p);
                };
                sp.Children.Add(aBtn);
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

            Button linkBtn = new Button { Content = new TextBlock { Text = "\uE71B", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = SubBrush }, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(4, 4, 12, 4) };
            linkBtn.Click += (s, ev) =>
            {
                DataPackage dp = new DataPackage();
                dp.SetText("https://vk.com/wall" + p.OwnerId + "_" + p.PostId);
                Clipboard.SetContent(dp);
                ShowToast("Post link copied");
            };
            bar.Children.Add(linkBtn);

            Button hideBtn = new Button { Content = new TextBlock { Text = "\uE711", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = SubBrush }, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(4, 4, 8, 4) };
            hideBtn.Click += async (s, ev) =>
            {
                try
                {
                    try { await _api.IgnoreNewsSourceAsync(p.OwnerId, p.PostId); } catch { }
                    sp.Visibility = Visibility.Collapsed;
                    ShowToast("Hidden post from feed");
                }
                catch (Exception ex) { ShowToast(ex.Message); }
            };
            bar.Children.Add(hideBtn);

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
                List<VkComment> list = await _api.GetCommentsAsync(p.OwnerId, p.PostId, 100, 0);
                if (list.Count == 0) DetailHost.Children.Add(new TextBlock { Text = "No comments yet.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                StackPanel commListHost = new StackPanel();
                Action<VkComment> addComm = (c) =>
                {
                    StackPanel row = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
                    Button cAuthorBtn = new Button
                    {
                        Background = new SolidColorBrush(Colors.Transparent),
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(0),
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Content = new TextBlock { Text = c.AuthorName + "  " + FormatUnix(c.DateUnix), FontSize = 12, Foreground = AccentBrush }
                    };
                    cAuthorBtn.Click += async (s, ev) =>
                    {
                        if (c.FromId > 0)
                            await OpenUserProfileAsync(new VkUser { Id = c.FromId, Name = c.AuthorName });
                        else if (c.FromId < 0)
                            await OpenGroupWallAsync(new VkGroup { Id = -c.FromId, Name = c.AuthorName });
                    };
                    row.Children.Add(cAuthorBtn);
                    row.Children.Add(new TextBlock { Text = c.Text, FontSize = 14, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
                    row.Children.Add(new Border { Height = 1, Background = LineBrush });
                    commListHost.Children.Add(row);
                };
                foreach (VkComment c in list) addComm(c);
                DetailHost.Children.Add(commListHost);
                int cOff = list.Count;
                if (list.Count >= 100)
                {
                    Button moreC = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 8, 0, 8), Margin = new Thickness(0, 4, 0, 12), Content = new TextBlock { Text = "load more comments", FontSize = 12, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                    moreC.Click += async (s, ev) =>
                    {
                        BusyRing.IsActive = true;
                        try
                        {
                            List<VkComment> next = await _api.GetCommentsAsync(p.OwnerId, p.PostId, 100, cOff);
                            cOff += next.Count;
                            foreach (VkComment nc in next) addComm(nc);
                            if (next.Count < 100) moreC.Visibility = Visibility.Collapsed;
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                        finally { BusyRing.IsActive = false; }
                    };
                    DetailHost.Children.Add(moreC);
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

        private void CloseDetailBtn_Click(object sender, RoutedEventArgs e) { DetailOverlay.Visibility = Visibility.Collapsed; PinCommunityBtn.Visibility = Visibility.Collapsed; _activeWallGroup = null; }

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
            FriendsBdayBtn.Background = _friendsMode == "birthdays" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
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
                    List<VkUser> reqs = await _api.GetFriendRequestsAsync(100);
                    if (reqs.Count == 0) FriendsHost.Children.Add(new TextBlock { Text = "No incoming friend requests.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                    foreach (VkUser u in reqs)
                    {
                        Grid g = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        StackPanel info = new StackPanel();
                        info.Children.Add(new TextBlock { Text = u.Name, FontSize = 16, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                        info.Children.Add(new TextBlock { Text = u.City, FontSize = 12, Foreground = SubBrush });
                        Button reqProfBtn = new Button
                        {
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            HorizontalContentAlignment = HorizontalAlignment.Left,
                            Background = new SolidColorBrush(Colors.Transparent),
                            BorderThickness = new Thickness(0),
                            Padding = new Thickness(0, 2, 6, 2),
                            Content = info
                        };
                        reqProfBtn.Click += async (s, ev) => await OpenUserProfileAsync(u);
                        Grid.SetColumn(reqProfBtn, 0);
                        g.Children.Add(reqProfBtn);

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

                _cachedFriends = await _api.GetFriendsAsync(5000);
                if (_friendsMode == "birthdays")
                {
                    List<VkUser> bdays = _cachedFriends.Where(x => !string.IsNullOrWhiteSpace(x.BDate)).ToList();
                    if (bdays.Count == 0) FriendsHost.Children.Add(new TextBlock { Text = "No friend birthdays listed.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                    foreach (VkUser u in bdays)
                    {
                        StackPanel bp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
                        bp.Children.Add(new TextBlock { Text = u.Name, FontSize = 17, FontWeight = FontWeights.Light, Foreground = WhiteBrush });
                        bp.Children.Add(new TextBlock { Text = "Birthday: " + u.BDate, FontSize = 12, Foreground = AccentBrush });
                        bp.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 8, 0, 0) });
                        FriendsHost.Children.Add(bp);
                    }
                    Log("Loaded " + bdays.Count + " friend birthdays.");
                    return;
                }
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
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid tapArea = new Grid();
            tapArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tapArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border uAv = BuildAvatar(u.PhotoUrl, 38);
            Grid.SetColumn(uAv, 0);
            tapArea.Children.Add(uAv);

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock { Text = u.Name, FontSize = 17, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            string sub = (u.IsOnline ? "online" : "offline") + (string.IsNullOrWhiteSpace(u.City) ? "" : "  •  " + u.City);
            left.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = u.IsOnline ? GreenBrush : SubBrush });
            Grid.SetColumn(left, 1);
            tapArea.Children.Add(left);

            Button profileBtn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0, 2, 6, 2),
                Content = tapArea
            };
            profileBtn.Click += async (s, ev) => await OpenUserProfileAsync(u);
            Grid.SetColumn(profileBtn, 0);
            Grid.SetColumnSpan(profileBtn, 2);
            g.Children.Add(profileBtn);

            Button msgBtn = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(10, 6, 4, 6), Content = new TextBlock { Text = "\uE8BD", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 18, Foreground = AccentBrush } };
            msgBtn.Click += async (s, ev) => await OpenChatAsync(u.Id, u.Name);
            Grid.SetColumn(msgBtn, 2);
            g.Children.Add(msgBtn);

            wrap.Children.Add(g);
            wrap.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 8, 0, 0) });
            return wrap;
        }


        private async Task OpenUserProfileAsync(VkUser initialUser)
        {
            if (initialUser == null || initialUser.Id <= 0) return;
            _activeWallGroup = null;
            PinCommunityBtn.Visibility = Visibility.Collapsed;
            DetailTitleTxt.Text = string.IsNullOrWhiteSpace(initialUser.Name) ? "profile" : initialUser.Name;
            DetailHost.Children.Clear();
            CommentInputBar.Visibility = Visibility.Collapsed;
            DetailOverlay.Visibility = Visibility.Visible;
            BusyRing.IsActive = true;
            try
            {
                VkUser u = initialUser;
                try
                {
                    VkUser fetched = await _api.GetUserByIdAsync(initialUser.Id);
                    if (fetched != null && fetched.Id > 0) u = fetched;
                }
                catch { }

                DetailTitleTxt.Text = string.IsNullOrWhiteSpace(u.Name) ? "profile" : u.Name;

                Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 14) };
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Border av = BuildAvatar(u.PhotoUrl, 72);
                Grid.SetColumn(av, 0);
                hdr.Children.Add(av);

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock { Text = u.Name, FontSize = 22, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap });
                if (!string.IsNullOrWhiteSpace(u.Status))
                    info.Children.Add(new TextBlock { Text = u.Status, FontSize = 13, Foreground = SubBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                string meta = (u.IsOnline ? "online" : "offline") + (string.IsNullOrWhiteSpace(u.City) ? "" : "  •  " + u.City) + (string.IsNullOrWhiteSpace(u.BDate) ? "" : "  •  " + u.BDate);
                info.Children.Add(new TextBlock { Text = meta, FontSize = 12, Foreground = u.IsOnline ? GreenBrush : SubBrush, Margin = new Thickness(0, 2, 0, 0) });

                Button chatBtn = new Button { Background = AccentBrush, BorderThickness = new Thickness(0), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 8, 0, 0), Content = new TextBlock { Text = "message", FontSize = 12, Foreground = new SolidColorBrush(Colors.White) } };
                chatBtn.Click += async (s, ev) => await OpenChatAsync(u.Id, u.Name);
                info.Children.Add(chatBtn);

                Grid.SetColumn(info, 1);
                hdr.Children.Add(info);
                DetailHost.Children.Add(hdr);
                DetailHost.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 0, 0, 12) });

                // Profile section tabs: Wall | Videos | Photos
                StackPanel tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
                Button tabWall = new Button { Background = AccentBrush, Foreground = new SolidColorBrush(Colors.White), BorderThickness = new Thickness(0), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0), Content = new TextBlock { Text = "wall", FontSize = 12 } };
                Button tabVideos = new Button { Background = new SolidColorBrush(Colors.Transparent), Foreground = SubBrush, BorderBrush = LineBrush, BorderThickness = new Thickness(1), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0), Content = new TextBlock { Text = "videos", FontSize = 12 } };
                Button tabPhotos = new Button { Background = new SolidColorBrush(Colors.Transparent), Foreground = SubBrush, BorderBrush = LineBrush, BorderThickness = new Thickness(1), Padding = new Thickness(12, 6, 12, 6), Content = new TextBlock { Text = "photos", FontSize = 12 } };
                tabRow.Children.Add(tabWall);
                tabRow.Children.Add(tabVideos);
                tabRow.Children.Add(tabPhotos);
                DetailHost.Children.Add(tabRow);

                StackPanel tabContent = new StackPanel();
                DetailHost.Children.Add(tabContent);

                Action<string> setTabStyle = (active) =>
                {
                    tabWall.Background = active == "wall" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
                    tabWall.Foreground = active == "wall" ? new SolidColorBrush(Colors.White) : SubBrush;
                    tabVideos.Background = active == "videos" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
                    tabVideos.Foreground = active == "videos" ? new SolidColorBrush(Colors.White) : SubBrush;
                    tabPhotos.Background = active == "photos" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
                    tabPhotos.Foreground = active == "photos" ? new SolidColorBrush(Colors.White) : SubBrush;
                };

                Func<Task> loadWallSection = async () =>
                {
                    setTabStyle("wall");
                    tabContent.Children.Clear();
                    BusyRing.IsActive = true;
                    try
                    {
                        Tuple<List<VkPost>, int> page = await _api.GetWallPageAsync(u.Id, 100, 0);
                        List<VkPost> posts = page.Item1;
                        int total = page.Item2;
                        tabContent.Children.Add(new TextBlock { Text = "WALL  (" + total + ")", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) });
                        if (posts.Count == 0)
                        {
                            tabContent.Children.Add(new TextBlock { Text = "No posts on this wall.", FontSize = 14, Foreground = SubBrush });
                            return;
                        }
                        StackPanel wHost = new StackPanel();
                        foreach (VkPost p in posts) wHost.Children.Add(BuildPostBlock(p));
                        tabContent.Children.Add(wHost);
                        int offset = 100;
                        if (offset < total || posts.Count >= 100)
                        {
                            Button moreW = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more posts", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                            moreW.Click += async (s, ev) =>
                            {
                                BusyRing.IsActive = true;
                                try
                                {
                                    Tuple<List<VkPost>, int> next = await _api.GetWallPageAsync(u.Id, 100, offset);
                                    offset += 100;
                                    foreach (VkPost np in next.Item1) wHost.Children.Add(BuildPostBlock(np));
                                    if (next.Item1.Count == 0 || (next.Item2 > 0 && offset >= next.Item2)) moreW.Visibility = Visibility.Collapsed;
                                }
                                catch (Exception ex) { ShowToast(ex.Message); }
                                finally { BusyRing.IsActive = false; }
                            };
                            tabContent.Children.Add(moreW);
                        }
                    }
                    catch (Exception ex) { tabContent.Children.Add(new TextBlock { Text = "Unable to load wall: " + ex.Message, FontSize = 13, Foreground = SubBrush, TextWrapping = TextWrapping.Wrap }); }
                    finally { BusyRing.IsActive = false; }
                };

                Func<Task> loadVideosSection = async () =>
                {
                    setTabStyle("videos");
                    tabContent.Children.Clear();
                    BusyRing.IsActive = true;
                    try
                    {
                        Tuple<List<VkVideo>, int> page = await _api.GetOwnerVideosAsync(u.Id, 100, 0);
                        List<VkVideo> vids = page.Item1;
                        int total = page.Item2;
                        tabContent.Children.Add(new TextBlock { Text = "VIDEOS  (" + total + ")", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) });
                        if (vids.Count == 0)
                        {
                            tabContent.Children.Add(new TextBlock { Text = "No videos available.", FontSize = 14, Foreground = SubBrush });
                            return;
                        }
                        StackPanel vHost = new StackPanel();
                        foreach (VkVideo v in vids) vHost.Children.Add(BuildSearchVideoRow(v));
                        tabContent.Children.Add(vHost);
                        int offset = 100;
                        if (offset < total || vids.Count >= 100)
                        {
                            Button moreV = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more videos", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                            moreV.Click += async (s, ev) =>
                            {
                                BusyRing.IsActive = true;
                                try
                                {
                                    Tuple<List<VkVideo>, int> next = await _api.GetOwnerVideosAsync(u.Id, 100, offset);
                                    offset += 100;
                                    foreach (VkVideo nv in next.Item1) vHost.Children.Add(BuildSearchVideoRow(nv));
                                    if (next.Item1.Count == 0 || (next.Item2 > 0 && offset >= next.Item2)) moreV.Visibility = Visibility.Collapsed;
                                }
                                catch (Exception ex) { ShowToast(ex.Message); }
                                finally { BusyRing.IsActive = false; }
                            };
                            tabContent.Children.Add(moreV);
                        }
                    }
                    catch (Exception ex) { tabContent.Children.Add(new TextBlock { Text = "Unable to load videos: " + ex.Message, FontSize = 13, Foreground = SubBrush, TextWrapping = TextWrapping.Wrap }); }
                    finally { BusyRing.IsActive = false; }
                };

                Func<Task> loadPhotosSection = async () =>
                {
                    setTabStyle("photos");
                    tabContent.Children.Clear();
                    BusyRing.IsActive = true;
                    try
                    {
                        Tuple<List<VkPhoto>, int> page = await _api.GetOwnerPhotosAsync(u.Id, 100, 0);
                        List<VkPhoto> phs = page.Item1;
                        int total = page.Item2;
                        tabContent.Children.Add(new TextBlock { Text = "PHOTOS  (" + total + ")", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) });
                        if (phs.Count == 0)
                        {
                            tabContent.Children.Add(new TextBlock { Text = "No photos available.", FontSize = 14, Foreground = SubBrush });
                            return;
                        }
                        StackPanel pHost = new StackPanel();
                        Action<List<VkPhoto>> appendPhotoGrid = (batch) =>
                        {
                            for (int i = 0; i < batch.Count; i += 2)
                            {
                                Grid r = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                                for (int c = 0; c < 2 && i + c < batch.Count; c++)
                                {
                                    VkPhoto ph = batch[i + c];
                                    Border tile = new Border { Height = 150, Background = new SolidColorBrush(Color.FromArgb(255, 18, 18, 18)) };
                                    if (!string.IsNullOrWhiteSpace(ph.ThumbUrl))
                                        try { tile.Child = new Image { Source = new BitmapImage(new Uri(ph.ThumbUrl)), Stretch = Stretch.UniformToFill }; } catch { }
                                    Button pb = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent), Content = tile };
                                    pb.Click += (s2, ev2) => OpenPhotoViewer(ph.FullUrl);
                                    Grid.SetColumn(pb, c * 2);
                                    r.Children.Add(pb);
                                }
                                pHost.Children.Add(r);
                            }
                        };
                        appendPhotoGrid(phs);
                        tabContent.Children.Add(pHost);
                        int offset = 100;
                        if (offset < total || phs.Count >= 100)
                        {
                            Button moreP = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more photos", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                            moreP.Click += async (s, ev) =>
                            {
                                BusyRing.IsActive = true;
                                try
                                {
                                    Tuple<List<VkPhoto>, int> next = await _api.GetOwnerPhotosAsync(u.Id, 100, offset);
                                    offset += 100;
                                    appendPhotoGrid(next.Item1);
                                    if (next.Item1.Count == 0 || (next.Item2 > 0 && offset >= next.Item2)) moreP.Visibility = Visibility.Collapsed;
                                }
                                catch (Exception ex) { ShowToast(ex.Message); }
                                finally { BusyRing.IsActive = false; }
                            };
                            tabContent.Children.Add(moreP);
                        }
                    }
                    catch (Exception ex) { tabContent.Children.Add(new TextBlock { Text = "Unable to load photos: " + ex.Message, FontSize = 13, Foreground = SubBrush, TextWrapping = TextWrapping.Wrap }); }
                    finally { BusyRing.IsActive = false; }
                };

                tabWall.Click += async (s, ev) => await loadWallSection();
                tabVideos.Click += async (s, ev) => await loadVideosSection();
                tabPhotos.Click += async (s, ev) => await loadPhotosSection();

                await loadWallSection();
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }


        // Gecko on-demand handoff (external browser/URI launch instead of crashing EdgeHTML WebView)
        public async void HandleProtocolCallback(Uri uri)
        {
            if (uri == null) return;
            string raw = uri.OriginalString;
            string candidate = raw;
            if (raw.IndexOf("access_token=", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                int idx = raw.IndexOf("access_token=", StringComparison.OrdinalIgnoreCase);
                candidate = "https://oauth.vk.com/blank.html#" + raw.Substring(idx);
            }
            try
            {
                if (TokenBox != null) TokenBox.Text = candidate;
                string extracted = VkApiService.ExtractTokenFromInput(candidate);
                if (string.IsNullOrWhiteSpace(extracted)) extracted = candidate;
                await CompleteSignInWithTokenAsync(extracted);
                ShowToast("Token received from Gecko callback.");
            }
            catch (Exception ex)
            {
                ShowToast("Callback error: " + ex.Message);
            }
        }

        private async Task<bool> LaunchGeckoOnDemandAsync(string targetUrl)
        {
            if (string.IsNullOrWhiteSpace(targetUrl)) return false;
            try
            {
                Uri uri = new Uri(targetUrl);
                var opts = new Windows.System.LauncherOptions();
                opts.TargetApplicationPackageFamilyName = "Gecko_8wekyb3d8bbwe";
                bool launched = await Windows.System.Launcher.LaunchUriAsync(uri, opts);
                if (launched) return true;
            }
            catch { }

            try
            {
                Uri uri = new Uri(targetUrl);
                return await Windows.System.Launcher.LaunchUriAsync(uri);
            }
            catch (Exception ex)
            {
                ShowToast("Unable to launch Gecko: " + ex.Message);
                return false;
            }
        }

        private async void VideoSearchBtn_Click(object sender, RoutedEventArgs e) { await LoadVideosAsync(VideoSearchBox.Text); }

        private async Task LoadVideosAsync(string query, long albumId = 0)
        {
            BusyRing.IsActive = true;
            try
            {
                if (VideoAlbumsHost.Children.Count == 0 && string.IsNullOrWhiteSpace(query))
                {
                    Button allVBtn = new Button { Background = AccentBrush, BorderThickness = new Thickness(0), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0), Content = new TextBlock { Text = "all videos", FontSize = 12, Foreground = WhiteBrush } };
                    allVBtn.Click += async (s, ev) => await LoadVideosAsync("", 0);
                    VideoAlbumsHost.Children.Add(allVBtn);
                    try
                    {
                        List<VkAlbum> vAlbums = await _api.GetVideoAlbumsAsync(100);
                        foreach (VkAlbum a in vAlbums)
                        {
                            Button ab = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = LineBrush, BorderThickness = new Thickness(2), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0), Content = new TextBlock { Text = a.Title + " (" + a.Size + ")", FontSize = 12, Foreground = WhiteBrush } };
                            ab.Click += async (s, ev) => await LoadVideosAsync("", a.Id);
                            VideoAlbumsHost.Children.Add(ab);
                        }
                    }
                    catch { }
                }
                VideosHost.Children.Clear();
                List<VkVideo> vids = (string.IsNullOrWhiteSpace(query) && albumId != 0) ? await _api.GetVideosByAlbumAsync(albumId, 100) : await _api.GetVideosAsync(query, 100, _videoFilterMode);
                foreach (VkVideo v in vids)
                {
                    StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
                    if (!string.IsNullOrWhiteSpace(v.ThumbUrl))
                    {
                        sp.Children.Add(new Image { Source = new BitmapImage(new Uri(v.ThumbUrl)), Stretch = Stretch.UniformToFill, Height = 170, Margin = new Thickness(0, 0, 0, 6) });
                    }
                    sp.Children.Add(new TextBlock { Text = v.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap });
                    TimeSpan ts = TimeSpan.FromSeconds(v.DurationSec);
                    Grid vMeta = new Grid { Margin = new Thickness(0, 2, 0, 0) };
                    vMeta.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    vMeta.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    TextBlock vStats = new TextBlock { Text = ts.ToString(@"m\:ss") + "  •  " + v.Views + " views", FontSize = 12, Foreground = SubBrush, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(vStats, 0);
                    vMeta.Children.Add(vStats);
                    Button saveVidBtn = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(1), Padding = new Thickness(8, 2, 8, 2), Content = new TextBlock { Text = "+ save", FontSize = 11, Foreground = AccentBrush } };
                    saveVidBtn.Click += async (s, ev) => { try { await _api.AddVideoToMyVideosAsync(v.OwnerId, v.VideoId); ShowToast("Saved to your videos"); } catch (Exception ex) { ShowToast(ex.Message); } };
                    Grid.SetColumn(saveVidBtn, 1);
                    vMeta.Children.Add(saveVidBtn);
                    sp.Children.Add(vMeta);

                    Button btn = new Button { Content = sp, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0) };
                    btn.Click += async (s, ev) => await OpenVideoAsync(v);
                    VideosHost.Children.Add(btn);
                    VideosHost.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 0, 0, 12) });
                }
                int vidOff = vids.Count;
                if (vids.Count >= 100)
                {
                    Button moreVTab = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 6, 0, 14), Content = new TextBlock { Text = "load more videos", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                    moreVTab.Click += async (s, ev) =>
                    {
                        BusyRing.IsActive = true;
                        try
                        {
                            List<VkVideo> next = (string.IsNullOrWhiteSpace(query) && albumId != 0) ? await _api.GetVideosByAlbumAsync(albumId, 100, vidOff) : await _api.GetVideosAsync(query, 100, _videoFilterMode, vidOff);
                            vidOff += next.Count;
                            foreach (VkVideo nv in next) VideosHost.Children.Insert(VideosHost.Children.Count - 1, BuildSearchVideoRow(nv));
                            if (next.Count < 100) moreVTab.Visibility = Visibility.Collapsed;
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                        finally { BusyRing.IsActive = false; }
                    };
                    VideosHost.Children.Add(moreVTab);
                }
                Log("Loaded " + vids.Count + " videos.");
            }
            catch (Exception ex) { Log("Videos err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async Task OpenPostVideoInAppAsync(VkPost p)
        {
            BusyRing.IsActive = true;
            try
            {
                VkVideo fetched = null;
                if (p.VideoOwnerId != 0 && p.VideoId != 0)
                {
                    try { fetched = await _api.GetSingleVideoAsync(p.VideoOwnerId, p.VideoId, p.VideoAccessKey); } catch { }
                }
                if (fetched != null)
                {
                    await OpenVideoAsync(fetched);
                }
                else
                {
                    await OpenVideoAsync(new VkVideo
                    {
                        OwnerId = p.VideoOwnerId,
                        VideoId = p.VideoId,
                        AccessKey = p.VideoAccessKey,
                        Title = p.VideoTitle,
                        PlayerUrl = p.VideoPlayerUrl
                    });
                }
            }
            finally { BusyRing.IsActive = false; }
        }

        private async Task OpenVideoAsync(VkVideo v)
        {
            if (v == null) return;
            if ((v.StreamUrls == null || v.StreamUrls.Count == 0) && v.OwnerId != 0 && v.VideoId != 0)
            {
                try
                {
                    VkVideo fresh = await _api.GetSingleVideoAsync(v.OwnerId, v.VideoId, v.AccessKey);
                    if (fresh != null)
                    {
                        if (fresh.StreamUrls != null && fresh.StreamUrls.Count > 0) v.StreamUrls = fresh.StreamUrls;
                        if (!string.IsNullOrWhiteSpace(fresh.DirectMp4Url)) v.DirectMp4Url = fresh.DirectMp4Url;
                        if (!string.IsNullOrWhiteSpace(fresh.PlayerUrl)) v.PlayerUrl = fresh.PlayerUrl;
                        if (string.IsNullOrWhiteSpace(v.Title) && !string.IsNullOrWhiteSpace(fresh.Title)) v.Title = fresh.Title;
                    }
                }
                catch { }
            }

            _activeVideoFallbackUrl = string.IsNullOrWhiteSpace(v.PlayerUrl) ? ("https://vk.com/video" + v.OwnerId + "_" + v.VideoId) : v.PlayerUrl;
            VideoTitleTxt.Text = string.IsNullOrWhiteSpace(v.Title) ? "VK Video" : v.Title;

            _currentVideoStreams = new Dictionary<string, string>();
            _currentVideoQualityOrder = new List<string>();
            if (v.StreamUrls != null)
            {
                foreach (KeyValuePair<string, string> kv in v.StreamUrls)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Value))
                    {
                        _currentVideoStreams[kv.Key] = kv.Value;
                        _currentVideoQualityOrder.Add(kv.Key);
                    }
                }
            }
            if (_currentVideoStreams.Count == 0 && !string.IsNullOrWhiteSpace(v.DirectMp4Url))
            {
                string lbl = v.DirectMp4Url.IndexOf(".m3u8", StringComparison.OrdinalIgnoreCase) >= 0 ? "HLS" : "MP4";
                _currentVideoStreams[lbl] = v.DirectMp4Url;
                _currentVideoQualityOrder.Add(lbl);
            }

            if (_currentVideoQualityOrder.Count > 0)
            {
                if (_isAudioPlaying)
                {
                    try { AudioPlayer.Pause(); _isAudioPlaying = false; AudioPlayPauseIcon.Text = "\uE768"; } catch { }
                }

                VideoWebPlayer.Visibility = Visibility.Collapsed;
                try { VideoWebPlayer.NavigateToString("<html><body style='background:#000'></body></html>"); } catch { }
                VideoPlayer.Visibility = Visibility.Visible;
                VideoOverlay.Visibility = Visibility.Visible;

                _suppressQualityEvent = true;
                VideoQualityPicker.ItemsSource = _currentVideoQualityOrder;
                int startIdx = _currentVideoQualityOrder.IndexOf("720p");
                if (startIdx < 0) startIdx = _currentVideoQualityOrder.IndexOf("1080p");
                if (startIdx < 0) startIdx = 0;
                _currentVideoQualityIdx = startIdx;
                VideoQualityPicker.SelectedIndex = startIdx;
                VideoQualityPicker.Visibility = _currentVideoQualityOrder.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                _suppressQualityEvent = false;

                await LoadVideoStreamUrlAsync(_currentVideoStreams[_currentVideoQualityOrder[startIdx]], TimeSpan.Zero);
            }
            else
            {
                VideoQualityPicker.Visibility = Visibility.Collapsed;
                VideoPlayer.Stop();
                VideoPlayer.Source = null;
                VideoPlayer.Visibility = Visibility.Collapsed;
                VideoWebPlayer.Visibility = Visibility.Visible;
                VideoWebPlayer.Navigate(new Uri(_activeVideoFallbackUrl));
                VideoOverlay.Visibility = Visibility.Visible;
                ShowToast("No direct stream returned by VK; using web fallback.");
            }
        }

        private async Task LoadVideoStreamUrlAsync(string url, TimeSpan resumePos)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            try
            {
                VideoPlayer.Stop();
                if (url.IndexOf(".m3u8", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    AdaptiveMediaSourceCreationResult res = await AdaptiveMediaSource.CreateFromUriAsync(new Uri(url));
                    if (res.Status == AdaptiveMediaSourceCreationStatus.Success && res.MediaSource != null)
                        VideoPlayer.SetMediaStreamSource(res.MediaSource);
                    else
                        VideoPlayer.Source = new Uri(url);
                }
                else
                {
                    VideoPlayer.Source = new Uri(url);
                }
                if (resumePos > TimeSpan.Zero) { try { VideoPlayer.Position = resumePos; } catch { } }
                VideoPlayer.Play();
            }
            catch (Exception ex)
            {
                Log("Video load err: " + ex.Message);
            }
        }

        private async void VideoQualityPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressQualityEvent) return;
            string q = VideoQualityPicker.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(q) || !_currentVideoStreams.ContainsKey(q)) return;
            _currentVideoQualityIdx = _currentVideoQualityOrder.IndexOf(q);
            TimeSpan pos = VideoPlayer.Position;
            await LoadVideoStreamUrlAsync(_currentVideoStreams[q], pos);
        }

        private async void VideoPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            Log("Video stream failed: " + (e != null ? e.ErrorMessage : "unknown"));
            if (_currentVideoQualityOrder.Count > _currentVideoQualityIdx + 1)
            {
                _currentVideoQualityIdx++;
                string nextQ = _currentVideoQualityOrder[_currentVideoQualityIdx];
                _suppressQualityEvent = true;
                VideoQualityPicker.SelectedIndex = _currentVideoQualityIdx;
                _suppressQualityEvent = false;
                ShowToast("Switching video quality to " + nextQ + "...");
                await LoadVideoStreamUrlAsync(_currentVideoStreams[nextQ], TimeSpan.Zero);
            }
            else if (!string.IsNullOrWhiteSpace(_activeVideoFallbackUrl))
            {
                VideoQualityPicker.Visibility = Visibility.Collapsed;
                VideoPlayer.Visibility = Visibility.Collapsed;
                VideoWebPlayer.Visibility = Visibility.Visible;
                VideoWebPlayer.Navigate(new Uri(_activeVideoFallbackUrl));
            }
        }

        private void CloseVideo()
        {
            VideoPlayer.Stop();
            VideoPlayer.Source = null;
            VideoPlayer.Visibility = Visibility.Collapsed;
            VideoQualityPicker.Visibility = Visibility.Collapsed;
            try { VideoWebPlayer.NavigateToString("<html><body style='background:#000'></body></html>"); } catch { }
            VideoWebPlayer.Visibility = Visibility.Collapsed;
            VideoOverlay.Visibility = Visibility.Collapsed;
        }
        private void CloseVideoBtn_Click(object sender, RoutedEventArgs e) { CloseVideo(); }
        private async void OpenVideoBrowserBtn_Click(object sender, RoutedEventArgs e) { if (!string.IsNullOrWhiteSpace(_activeVideoFallbackUrl)) await Launcher.LaunchUriAsync(new Uri(_activeVideoFallbackUrl)); }

        private async void MusicSearchBtn_Click(object sender, RoutedEventArgs e) { await LoadMusicAsync(MusicSearchBox.Text); }

        private async Task LoadMusicAsync(string query)
        {
            BusyRing.IsActive = true;
            try
            {
                MusicHost.Children.Clear();
                string q = query != null ? query.Trim() : "";
                Tuple<List<VkAudio>, int> page = string.IsNullOrWhiteSpace(q)
                    ? await _api.GetAudioAsync(null, 100, 0)
                    : await _api.SearchAudioAsync(q, 100, 0);

                List<VkAudio> tracks = page.Item1;
                int total = page.Item2;
                _audioPlaylist = new List<VkAudio>(tracks);

                if (tracks.Count == 0)
                {
                    MusicHost.Children.Add(new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(q) ? "No audio tracks found. Sign in with an official VK client token (e.g. App ID 6287487) for full VK Music access." : "No matching tracks found.",
                        FontSize = 14,
                        FontWeight = FontWeights.Light,
                        Foreground = SubBrush,
                        TextWrapping = TextWrapping.Wrap
                    });
                    return;
                }

                MusicHost.Children.Add(new TextBlock
                {
                    Text = (string.IsNullOrWhiteSpace(q) ? "MY MUSIC" : "SEARCH RESULTS") + "  (" + total + ")",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = AccentBrush,
                    Margin = new Thickness(0, 0, 0, 8)
                });

                StackPanel tracksHost = new StackPanel();
                for (int i = 0; i < tracks.Count; i++) tracksHost.Children.Add(BuildAudioRow(tracks[i], i));
                MusicHost.Children.Add(tracksHost);

                int offset = 100;
                if (tracks.Count > 0 && (offset < total || tracks.Count >= 100))
                {
                    Button moreAud = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more tracks", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                    moreAud.Click += async (s, ev) =>
                    {
                        BusyRing.IsActive = true;
                        try
                        {
                            Tuple<List<VkAudio>, int> next = string.IsNullOrWhiteSpace(q)
                                ? await _api.GetAudioAsync(null, 100, offset)
                                : await _api.SearchAudioAsync(q, 100, offset);
                            offset += 100;
                            foreach (VkAudio t in next.Item1)
                            {
                                int idx = _audioPlaylist.Count;
                                _audioPlaylist.Add(t);
                                tracksHost.Children.Add(BuildAudioRow(t, idx));
                            }
                            if (next.Item1.Count == 0 || (next.Item2 > 0 && offset >= next.Item2)) moreAud.Visibility = Visibility.Collapsed;
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                        finally { BusyRing.IsActive = false; }
                    };
                    MusicHost.Children.Add(moreAud);
                }
                Log("Loaded " + tracks.Count + " / " + total + " audio tracks.");
            }
            catch (Exception ex)
            {
                Log("Music err: " + ex.Message);
                MusicHost.Children.Add(new TextBlock
                {
                    Text = "VK Audio error: " + ex.Message + "\n\nTip: Sign in with an official VK client token (App ID 6287487) in Settings for full VK Music access.",
                    FontSize = 13,
                    Foreground = SubBrush,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            finally { BusyRing.IsActive = false; }
        }

        private UIElement BuildAudioRow(VkAudio track, int playlistIndex)
        {
            Grid row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border iconBox = new Border { Width = 38, Height = 38, Background = new SolidColorBrush(Color.FromArgb(255, 22, 22, 22)), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            iconBox.Child = new TextBlock { Text = "\uE8D6", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Foreground = AccentBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(iconBox, 0);
            row.Children.Add(iconBox);

            StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            meta.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(track.Title) ? "Untitled" : track.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            meta.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(track.Artist) ? "Unknown artist" : track.Artist, FontSize = 12, Foreground = SubBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(meta, 1);
            row.Children.Add(meta);

            TimeSpan dur = TimeSpan.FromSeconds(track.DurationSec);
            string durStr = dur.TotalHours >= 1 ? dur.ToString(@"h\:mm\:ss") : dur.ToString(@"m\:ss");
            TextBlock durTxt = new TextBlock { Text = durStr, FontSize = 11, Foreground = SubBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(durTxt, 2);
            row.Children.Add(durTxt);

            Button btn = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0, 2, 0, 2), Content = row };
            btn.Click += async (s, ev) =>
            {
                _audioIndex = playlistIndex;
                await PlayAudioTrackAsync(track);
            };
            return btn;
        }

        private async Task PlayPostAudioAsync(VkPost p)
        {
            VkAudio track = new VkAudio
            {
                OwnerId = p.AudioOwnerId,
                AudioId = p.AudioId,
                AccessKey = p.AudioAccessKey,
                Title = p.AudioTitle,
                Artist = p.AuthorName,
                Url = p.AudioUrl
            };
            int dash = p.AudioTitle != null ? p.AudioTitle.IndexOf(" - ") : -1;
            if (dash > 0)
            {
                track.Artist = p.AudioTitle.Substring(0, dash).Trim();
                track.Title = p.AudioTitle.Substring(dash + 3).Trim();
            }
            _audioPlaylist = new List<VkAudio> { track };
            _audioIndex = 0;
            await PlayAudioTrackAsync(track);
        }

        private async Task PlayAudioTrackAsync(VkAudio track)
        {
            if (track == null) return;
            string url = track.Url;
            if (string.IsNullOrWhiteSpace(url) && track.OwnerId != 0 && track.AudioId != 0)
            {
                BusyRing.IsActive = true;
                try
                {
                    VkAudio fetched = await _api.GetAudioByIdAsync(track.OwnerId, track.AudioId, track.AccessKey);
                    if (fetched != null && !string.IsNullOrWhiteSpace(fetched.Url))
                    {
                        url = fetched.Url;
                        track.Url = url;
                    }
                }
                catch (Exception ex) { Log("Audio resolve err: " + ex.Message); }
                finally { BusyRing.IsActive = false; }
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                ShowToast("VK did not return a stream URL for this track.");
                return;
            }

            AudioNowTitleTxt.Text = string.IsNullOrWhiteSpace(track.Title) ? "VK Audio" : track.Title;
            AudioNowArtistTxt.Text = string.IsNullOrWhiteSpace(track.Artist) ? "" : track.Artist;
            AudioPlayerBar.Visibility = Visibility.Visible;

            try
            {
                AudioPlayer.Stop();
                if (url.IndexOf(".m3u8", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    AdaptiveMediaSourceCreationResult res = await AdaptiveMediaSource.CreateFromUriAsync(new Uri(url));
                    if (res.Status == AdaptiveMediaSourceCreationStatus.Success && res.MediaSource != null)
                        AudioPlayer.SetMediaStreamSource(res.MediaSource);
                    else
                        AudioPlayer.Source = new Uri(url);
                }
                else
                {
                    AudioPlayer.Source = new Uri(url);
                }
                AudioPlayer.Play();
                _isAudioPlaying = true;
                AudioPlayPauseIcon.Text = "\uE769";
            }
            catch (Exception ex)
            {
                Log("Audio play err: " + ex.Message);
                ShowToast("Audio playback error: " + ex.Message);
            }
        }

        private void AudioPlayPauseBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_isAudioPlaying)
            {
                AudioPlayer.Pause();
                _isAudioPlaying = false;
                AudioPlayPauseIcon.Text = "\uE768";
            }
            else
            {
                AudioPlayer.Play();
                _isAudioPlaying = true;
                AudioPlayPauseIcon.Text = "\uE769";
            }
        }

        private async void AudioPrevBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_audioPlaylist.Count == 0) return;
            _audioIndex = (_audioIndex - 1 + _audioPlaylist.Count) % _audioPlaylist.Count;
            await PlayAudioTrackAsync(_audioPlaylist[_audioIndex]);
        }

        private async void AudioNextBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_audioPlaylist.Count == 0) return;
            _audioIndex = (_audioIndex + 1) % _audioPlaylist.Count;
            await PlayAudioTrackAsync(_audioPlaylist[_audioIndex]);
        }

        private void CloseAudioBarBtn_Click(object sender, RoutedEventArgs e)
        {
            AudioPlayer.Stop();
            AudioPlayer.Source = null;
            _isAudioPlaying = false;
            AudioPlayerBar.Visibility = Visibility.Collapsed;
        }

        private async void AudioPlayer_MediaEnded(object sender, RoutedEventArgs e)
        {
            if (_audioPlaylist.Count > 1 && _audioIndex + 1 < _audioPlaylist.Count)
            {
                _audioIndex++;
                await PlayAudioTrackAsync(_audioPlaylist[_audioIndex]);
            }
            else
            {
                _isAudioPlaying = false;
                AudioPlayPauseIcon.Text = "\uE768";
            }
        }

        private void AudioPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            _isAudioPlaying = false;
            AudioPlayPauseIcon.Text = "\uE768";
            Log("Audio failed: " + (e != null ? e.ErrorMessage : "unknown"));
            ShowToast("Unable to play audio stream.");
        }

        private async Task LoadPhotosAndAlbumsAsync(long albumId)
        {
            BusyRing.IsActive = true;
            try
            {
                if (AlbumsHost.Children.Count == 0)
                {
                    List<VkAlbum> albums = await _api.GetPhotoAlbumsAsync(100);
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
                List<VkPhoto> photos = await _api.GetPhotosAsync(albumId, 100);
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
                int phOff = photos.Count;
                if (photos.Count >= 100)
                {
                    Button morePh = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more photos", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                    morePh.Click += async (s, ev) =>
                    {
                        BusyRing.IsActive = true;
                        try
                        {
                            List<VkPhoto> next = await _api.GetPhotosAsync(albumId, 100, phOff);
                            phOff += next.Count;
                            for (int i = 0; i < next.Count; i += 2)
                            {
                                Grid row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                                row.Children.Add(BuildPhotoTile(next[i], 0));
                                if (i + 1 < next.Count) row.Children.Add(BuildPhotoTile(next[i + 1], 2));
                                PhotosHost.Children.Insert(PhotosHost.Children.Count - 1, row);
                            }
                            if (next.Count < 100) morePh.Visibility = Visibility.Collapsed;
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                        finally { BusyRing.IsActive = false; }
                    };
                    PhotosHost.Children.Add(morePh);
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
                List<VkGroup> groups = await _api.GetGroupsAsync(query, 1000);
                foreach (VkGroup g in groups)
                {
                    Grid row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    Button openWall = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
                    Grid gInner = new Grid();
                    gInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    gInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    Border gAv = BuildAvatar(g.PhotoUrl, 40);
                    Grid.SetColumn(gAv, 0);
                    gInner.Children.Add(gAv);
                    StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(new TextBlock { Text = g.Name, FontSize = 17, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                    sp.Children.Add(new TextBlock { Text = "@" + g.ScreenName + (g.MembersCount > 0 ? "  •  " + g.MembersCount + " members" : ""), FontSize = 12, Foreground = SubBrush });
                    Grid.SetColumn(sp, 1);
                    gInner.Children.Add(sp);
                    openWall.Content = gInner;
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
            _activeWallGroup = g;
            DetailTitleTxt.Text = g.Name;
            PinCommunityBtn.Visibility = Visibility.Visible;
            DetailHost.Children.Clear();
            CommentInputBar.Visibility = Visibility.Collapsed;
            DetailOverlay.Visibility = Visibility.Visible;

            StackPanel tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            Button tabWall = new Button { Background = AccentBrush, Foreground = new SolidColorBrush(Colors.White), BorderThickness = new Thickness(0), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0), Content = new TextBlock { Text = "wall", FontSize = 12 } };
            Button tabVideos = new Button { Background = new SolidColorBrush(Colors.Transparent), Foreground = SubBrush, BorderBrush = LineBrush, BorderThickness = new Thickness(1), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0), Content = new TextBlock { Text = "videos", FontSize = 12 } };
            Button tabPhotos = new Button { Background = new SolidColorBrush(Colors.Transparent), Foreground = SubBrush, BorderBrush = LineBrush, BorderThickness = new Thickness(1), Padding = new Thickness(12, 6, 12, 6), Content = new TextBlock { Text = "photos", FontSize = 12 } };
            tabRow.Children.Add(tabWall);
            tabRow.Children.Add(tabVideos);
            tabRow.Children.Add(tabPhotos);
            DetailHost.Children.Add(tabRow);

            StackPanel tabContent = new StackPanel();
            DetailHost.Children.Add(tabContent);

            Action<string> setTabStyle = (active) =>
            {
                tabWall.Background = active == "wall" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
                tabWall.Foreground = active == "wall" ? new SolidColorBrush(Colors.White) : SubBrush;
                tabVideos.Background = active == "videos" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
                tabVideos.Foreground = active == "videos" ? new SolidColorBrush(Colors.White) : SubBrush;
                tabPhotos.Background = active == "photos" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
                tabPhotos.Foreground = active == "photos" ? new SolidColorBrush(Colors.White) : SubBrush;
            };

            Func<Task> loadWallSection = async () =>
            {
                setTabStyle("wall");
                tabContent.Children.Clear();
                BusyRing.IsActive = true;
                try
                {
                    Grid wsBar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                    wsBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    wsBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                    wsBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    TextBox wsBox = new TextBox { PlaceholderText = "search posts in " + g.Name + "...", Background = new SolidColorBrush(Colors.Black), Foreground = WhiteBrush, BorderBrush = LineBrush, BorderThickness = new Thickness(2) };
                    Grid.SetColumn(wsBox, 0);
                    wsBar.Children.Add(wsBox);
                    Button wsBtn = new Button { Background = AccentBrush, BorderThickness = new Thickness(0), Padding = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Stretch, Content = new TextBlock { Text = "\uE721", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = new SolidColorBrush(Colors.White) } };
                    Grid.SetColumn(wsBtn, 2);
                    wsBar.Children.Add(wsBtn);

                    TextBlock countTxt = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) };
                    StackPanel wallPostsHost = new StackPanel();
                    StackPanel wallPagerHost = new StackPanel();

                    Func<string, Task> renderWallOrSearch = async (string q) =>
                    {
                        BusyRing.IsActive = true;
                        try
                        {
                            wallPostsHost.Children.Clear();
                            wallPagerHost.Children.Clear();
                            bool isSearch = !string.IsNullOrWhiteSpace(q);
                            Tuple<List<VkPost>, int> page = isSearch
                                ? await _api.SearchWallPageAsync(-g.Id, q, 100, 0)
                                : await _api.GetWallPageAsync(-g.Id, 100, 0);

                            List<VkPost> posts = page.Item1;
                            int total = page.Item2;
                            countTxt.Text = (isSearch ? "SEARCH RESULTS" : "ALL WALL POSTS") + "  (" + total + ")";

                            if (posts.Count == 0)
                                wallPostsHost.Children.Add(new TextBlock { Text = isSearch ? "No matching posts." : "No posts on this wall.", FontSize = 14, Foreground = SubBrush });
                            foreach (VkPost p in posts) wallPostsHost.Children.Add(BuildPostBlock(p));

                            int offset = 100;
                            if (posts.Count > 0 && (offset < total || posts.Count >= 100))
                            {
                                Button moreBtn = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = isSearch ? "load more results" : "load more posts", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                                moreBtn.Click += async (s2, ev2) =>
                                {
                                    BusyRing.IsActive = true;
                                    try
                                    {
                                        Tuple<List<VkPost>, int> next = isSearch
                                            ? await _api.SearchWallPageAsync(-g.Id, q, 100, offset)
                                            : await _api.GetWallPageAsync(-g.Id, 100, offset);
                                        offset += 100;
                                        foreach (VkPost mp in next.Item1) wallPostsHost.Children.Add(BuildPostBlock(mp));
                                        if (next.Item1.Count == 0 || (next.Item2 > 0 && offset >= next.Item2)) moreBtn.Visibility = Visibility.Collapsed;
                                    }
                                    catch (Exception ex) { ShowToast(ex.Message); }
                                    finally { BusyRing.IsActive = false; }
                                };
                                wallPagerHost.Children.Add(moreBtn);
                            }
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                        finally { BusyRing.IsActive = false; }
                    };

                    wsBtn.Click += async (s, ev) => { await renderWallOrSearch(wsBox.Text != null ? wsBox.Text.Trim() : ""); };

                    tabContent.Children.Add(wsBar);
                    tabContent.Children.Add(countTxt);
                    tabContent.Children.Add(wallPostsHost);
                    tabContent.Children.Add(wallPagerHost);

                    await renderWallOrSearch("");
                }
                catch (Exception ex) { ShowToast(ex.Message); }
                finally { BusyRing.IsActive = false; }
            };

            Func<Task> loadVideosSection = async () =>
            {
                setTabStyle("videos");
                tabContent.Children.Clear();
                BusyRing.IsActive = true;
                try
                {
                    Tuple<List<VkVideo>, int> page = await _api.GetOwnerVideosAsync(-g.Id, 100, 0);
                    List<VkVideo> vids = page.Item1;
                    int total = page.Item2;
                    tabContent.Children.Add(new TextBlock { Text = "COMMUNITY VIDEOS  (" + total + ")", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) });
                    if (vids.Count == 0)
                    {
                        tabContent.Children.Add(new TextBlock { Text = "No videos in this community's Videos section.", FontSize = 14, Foreground = SubBrush });
                        return;
                    }
                    StackPanel vHost = new StackPanel();
                    foreach (VkVideo v in vids) vHost.Children.Add(BuildSearchVideoRow(v));
                    tabContent.Children.Add(vHost);
                    int offset = 100;
                    if (offset < total || vids.Count >= 100)
                    {
                        Button moreV = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more videos", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                        moreV.Click += async (s, ev) =>
                        {
                            BusyRing.IsActive = true;
                            try
                            {
                                Tuple<List<VkVideo>, int> next = await _api.GetOwnerVideosAsync(-g.Id, 100, offset);
                                offset += 100;
                                foreach (VkVideo nv in next.Item1) vHost.Children.Add(BuildSearchVideoRow(nv));
                                if (next.Item1.Count == 0 || (next.Item2 > 0 && offset >= next.Item2)) moreV.Visibility = Visibility.Collapsed;
                            }
                            catch (Exception ex) { ShowToast(ex.Message); }
                            finally { BusyRing.IsActive = false; }
                        };
                        tabContent.Children.Add(moreV);
                    }
                }
                catch (Exception ex) { ShowToast(ex.Message); }
                finally { BusyRing.IsActive = false; }
            };

            Func<Task> loadPhotosSection = async () =>
            {
                setTabStyle("photos");
                tabContent.Children.Clear();
                BusyRing.IsActive = true;
                try
                {
                    Tuple<List<VkPhoto>, int> page = await _api.GetOwnerPhotosAsync(-g.Id, 100, 0);
                    List<VkPhoto> phs = page.Item1;
                    int total = page.Item2;
                    tabContent.Children.Add(new TextBlock { Text = "COMMUNITY PHOTOS  (" + total + ")", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) });
                    if (phs.Count == 0)
                    {
                        tabContent.Children.Add(new TextBlock { Text = "No photos in this community's Photos section.", FontSize = 14, Foreground = SubBrush });
                        return;
                    }
                    StackPanel pHost = new StackPanel();
                    Action<List<VkPhoto>> appendPhotoGrid = (batch) =>
                    {
                        for (int i = 0; i < batch.Count; i += 2)
                        {
                            Grid r = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            for (int c = 0; c < 2 && i + c < batch.Count; c++)
                            {
                                VkPhoto ph = batch[i + c];
                                Border tile = new Border { Height = 150, Background = new SolidColorBrush(Color.FromArgb(255, 18, 18, 18)) };
                                if (!string.IsNullOrWhiteSpace(ph.ThumbUrl))
                                    try { tile.Child = new Image { Source = new BitmapImage(new Uri(ph.ThumbUrl)), Stretch = Stretch.UniformToFill }; } catch { }
                                Button pb = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent), Content = tile };
                                pb.Click += (s2, ev2) => OpenPhotoViewer(ph.FullUrl);
                                Grid.SetColumn(pb, c * 2);
                                r.Children.Add(pb);
                            }
                            pHost.Children.Add(r);
                        }
                    };
                    appendPhotoGrid(phs);
                    tabContent.Children.Add(pHost);
                    int offset = 100;
                    if (offset < total || phs.Count >= 100)
                    {
                        Button moreP = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more photos", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                        moreP.Click += async (s, ev) =>
                        {
                            BusyRing.IsActive = true;
                            try
                            {
                                Tuple<List<VkPhoto>, int> next = await _api.GetOwnerPhotosAsync(-g.Id, 100, offset);
                                offset += 100;
                                appendPhotoGrid(next.Item1);
                                if (next.Item1.Count == 0 || (next.Item2 > 0 && offset >= next.Item2)) moreP.Visibility = Visibility.Collapsed;
                            }
                            catch (Exception ex) { ShowToast(ex.Message); }
                            finally { BusyRing.IsActive = false; }
                        };
                        tabContent.Children.Add(moreP);
                    }
                }
                catch (Exception ex) { ShowToast(ex.Message); }
                finally { BusyRing.IsActive = false; }
            };

            tabWall.Click += async (s, ev) => await loadWallSection();
            tabVideos.Click += async (s, ev) => await loadVideosSection();
            tabPhotos.Click += async (s, ev) => await loadPhotosSection();

            await loadWallSection();
        }

        private async Task LoadDocsAsync()
        {
            BusyRing.IsActive = true;
            try
            {
                DocsHost.Children.Clear();
                List<VkDoc> docs = await _api.GetDocsAsync(2000);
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
                List<VkPost> posts = await _api.GetFavePostsAsync(100, 0);
                if (posts.Count == 0) FaveHost.Children.Add(new TextBlock { Text = "No bookmarked posts.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                StackPanel fList = new StackPanel();
                foreach (VkPost p in posts) fList.Children.Add(BuildPostBlock(p));
                FaveHost.Children.Add(fList);
                int fOff = posts.Count;
                if (posts.Count >= 100)
                {
                    Button moreF = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 6, 0, 14), Content = new TextBlock { Text = "load more bookmarks", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                    moreF.Click += async (s, ev) =>
                    {
                        BusyRing.IsActive = true;
                        try
                        {
                            List<VkPost> next = await _api.GetFavePostsAsync(100, fOff);
                            fOff += next.Count;
                            foreach (VkPost np in next) fList.Children.Add(BuildPostBlock(np));
                            if (next.Count < 100) moreF.Visibility = Visibility.Collapsed;
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                        finally { BusyRing.IsActive = false; }
                    };
                    FaveHost.Children.Add(moreF);
                }
                Log("Loaded " + posts.Count + " bookmarks.");
            }
            catch (Exception ex) { Log("Fave err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private UIElement BuildAlertRow(VkNotification a)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            sp.Children.Add(new TextBlock { Text = a.Type.ToUpper(), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush });
            sp.Children.Add(new TextBlock { Text = a.Summary, FontSize = 14, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
            sp.Children.Add(new TextBlock { Text = FormatUnix(a.DateUnix), FontSize = 11, Foreground = SubBrush, Margin = new Thickness(0, 0, 0, 8) });
            sp.Children.Add(new Border { Height = 1, Background = LineBrush });
            return sp;
        }

        private async Task LoadAlertsAsync()
        {
            BusyRing.IsActive = true;
            try
            {
                AlertsHost.Children.Clear();
                Tuple<List<VkNotification>, string> page = await _api.GetNotificationsPagedAsync("", 100);
                List<VkNotification> alerts = page.Item1;
                string nextFrom = page.Item2;
                if (alerts.Count == 0) AlertsHost.Children.Add(new TextBlock { Text = "No recent alerts.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                StackPanel listHost = new StackPanel();
                foreach (VkNotification a in alerts) listHost.Children.Add(BuildAlertRow(a));
                AlertsHost.Children.Add(listHost);
                if (!string.IsNullOrWhiteSpace(nextFrom))
                {
                    Button moreAl = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more alerts", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                    moreAl.Click += async (s, ev) =>
                    {
                        BusyRing.IsActive = true;
                        try
                        {
                            Tuple<List<VkNotification>, string> next = await _api.GetNotificationsPagedAsync(nextFrom, 100);
                            nextFrom = next.Item2;
                            foreach (VkNotification na in next.Item1) listHost.Children.Add(BuildAlertRow(na));
                            if (next.Item1.Count == 0 || string.IsNullOrWhiteSpace(nextFrom)) moreAl.Visibility = Visibility.Collapsed;
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                        finally { BusyRing.IsActive = false; }
                    };
                    AlertsHost.Children.Add(moreAl);
                }
                Log("Loaded " + alerts.Count + " alerts.");
            }
            catch (Exception ex) { Log("Alerts err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async void GlobalSearchBtn_Click(object sender, RoutedEventArgs e) { await RunGlobalSearchAsync(GlobalSearchBox.Text); }

        private UIElement BuildSearchGroupRow(VkGroup g)
        {
            StackPanel wrap = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button openWall = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
            Grid gInner = new Grid();
            gInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            gInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border gAv = BuildAvatar(g.PhotoUrl, 38);
            Grid.SetColumn(gAv, 0);
            gInner.Children.Add(gAv);
            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = g.Name, FontSize = 16, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = "@" + g.ScreenName + (g.MembersCount > 0 ? "  •  " + g.MembersCount + " members" : ""), FontSize = 12, Foreground = SubBrush });
            Grid.SetColumn(sp, 1);
            gInner.Children.Add(sp);
            openWall.Content = gInner;
            openWall.Click += async (s, ev) => await OpenGroupWallAsync(g);
            wrap.Children.Add(openWall);
            wrap.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 8, 0, 0) });
            return wrap;
        }

        private UIElement BuildSearchVideoRow(VkVideo v)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button btn = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0) };
            StackPanel inner = new StackPanel();
            inner.Children.Add(new TextBlock { Text = VkApiService.CleanVkMarkup(v.Title), FontSize = 15, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap });
            TimeSpan ts = TimeSpan.FromSeconds(v.DurationSec);
            inner.Children.Add(new TextBlock { Text = ts.ToString(@"m\:ss") + "  •  " + v.Views + " views", FontSize = 12, Foreground = SubBrush, Margin = new Thickness(0, 2, 0, 0) });
            btn.Content = inner;
            btn.Click += async (s, ev) => await OpenVideoAsync(v);
            sp.Children.Add(btn);
            sp.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 8, 0, 0) });
            return sp;
        }

        private async Task RunGlobalSearchAsync(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            string q = query.Trim();
            BusyRing.IsActive = true;
            try
            {
                SearchHost.Children.Clear();

                // 1. Communities (40 per page + load more)
                List<VkGroup> groups = new List<VkGroup>();
                try { groups = await _api.SearchGroupsAsync(q, 40, 0); } catch { }
                if (groups.Count > 0)
                {
                    SearchHost.Children.Add(new TextBlock { Text = "COMMUNITIES (" + groups.Count + "+)", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) });
                    StackPanel grpHost = new StackPanel();
                    foreach (VkGroup g in groups) grpHost.Children.Add(BuildSearchGroupRow(g));
                    SearchHost.Children.Add(grpHost);
                    int gOff = groups.Count;
                    if (groups.Count >= 40)
                    {
                        Button moreG = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 8, 0, 8), Margin = new Thickness(0, 4, 0, 12), Content = new TextBlock { Text = "load more communities", FontSize = 12, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                        moreG.Click += async (s, ev) =>
                        {
                            BusyRing.IsActive = true;
                            try
                            {
                                List<VkGroup> next = await _api.SearchGroupsAsync(q, 40, gOff);
                                gOff += next.Count;
                                foreach (VkGroup ng in next) grpHost.Children.Add(BuildSearchGroupRow(ng));
                                if (next.Count < 40) moreG.Visibility = Visibility.Collapsed;
                            }
                            catch (Exception ex) { ShowToast(ex.Message); }
                            finally { BusyRing.IsActive = false; }
                        };
                        SearchHost.Children.Add(moreG);
                    }
                }

                // 2. Videos (30 per page + load more)
                List<VkVideo> vids = new List<VkVideo>();
                try { vids = await _api.GetVideosAsync(q, 30, "all", 0); } catch { }
                if (vids.Count > 0)
                {
                    SearchHost.Children.Add(new TextBlock { Text = "VIDEOS (" + vids.Count + "+)", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 10, 0, 8) });
                    StackPanel vHost = new StackPanel();
                    foreach (VkVideo v in vids) vHost.Children.Add(BuildSearchVideoRow(v));
                    SearchHost.Children.Add(vHost);
                    int vOff = vids.Count;
                    if (vids.Count >= 30)
                    {
                        Button moreV = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 8, 0, 8), Margin = new Thickness(0, 4, 0, 12), Content = new TextBlock { Text = "load more videos", FontSize = 12, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                        moreV.Click += async (s, ev) =>
                        {
                            BusyRing.IsActive = true;
                            try
                            {
                                List<VkVideo> next = await _api.GetVideosAsync(q, 30, "all", vOff);
                                vOff += next.Count;
                                foreach (VkVideo nv in next) vHost.Children.Add(BuildSearchVideoRow(nv));
                                if (next.Count < 30) moreV.Visibility = Visibility.Collapsed;
                            }
                            catch (Exception ex) { ShowToast(ex.Message); }
                            finally { BusyRing.IsActive = false; }
                        };
                        SearchHost.Children.Add(moreV);
                    }
                }

                // 3. People (30 per page + load more)
                List<VkUser> users = new List<VkUser>();
                try { users = await _api.SearchUsersAsync(q, 30, 0); } catch { }
                if (users.Count > 0)
                {
                    SearchHost.Children.Add(new TextBlock { Text = "PEOPLE (" + users.Count + "+)", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 10, 0, 8) });
                    StackPanel uHost = new StackPanel();
                    foreach (VkUser u in users) uHost.Children.Add(BuildUserRow(u));
                    SearchHost.Children.Add(uHost);
                    int uOff = users.Count;
                    if (users.Count >= 30)
                    {
                        Button moreU = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 8, 0, 8), Margin = new Thickness(0, 4, 0, 12), Content = new TextBlock { Text = "load more people", FontSize = 12, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                        moreU.Click += async (s, ev) =>
                        {
                            BusyRing.IsActive = true;
                            try
                            {
                                List<VkUser> next = await _api.SearchUsersAsync(q, 30, uOff);
                                uOff += next.Count;
                                foreach (VkUser nu in next) uHost.Children.Add(BuildUserRow(nu));
                                if (next.Count < 30) moreU.Visibility = Visibility.Collapsed;
                            }
                            catch (Exception ex) { ShowToast(ex.Message); }
                            finally { BusyRing.IsActive = false; }
                        };
                        SearchHost.Children.Add(moreU);
                    }
                }

                // 4. Posts (50 per page + endless next_from load more)
                Tuple<List<VkPost>, string> pRes = Tuple.Create(new List<VkPost>(), "");
                try { pRes = await _api.SearchPostsPagedAsync(q, "", 50); } catch { }
                if (pRes.Item1.Count > 0)
                {
                    SearchHost.Children.Add(new TextBlock { Text = "POSTS (" + pRes.Item1.Count + "+)", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 10, 0, 8) });
                    StackPanel pHost = new StackPanel();
                    foreach (VkPost p in pRes.Item1) pHost.Children.Add(BuildPostBlock(p));
                    SearchHost.Children.Add(pHost);
                    string pNext = pRes.Item2;
                    if (!string.IsNullOrWhiteSpace(pNext))
                    {
                        Button moreP = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 8, 0, 8), Margin = new Thickness(0, 4, 0, 14), Content = new TextBlock { Text = "load more posts", FontSize = 12, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                        moreP.Click += async (s, ev) =>
                        {
                            BusyRing.IsActive = true;
                            try
                            {
                                Tuple<List<VkPost>, string> next = await _api.SearchPostsPagedAsync(q, pNext, 50);
                                pNext = next.Item2;
                                foreach (VkPost np in next.Item1) pHost.Children.Add(BuildPostBlock(np));
                                if (string.IsNullOrWhiteSpace(pNext) || next.Item1.Count == 0) moreP.Visibility = Visibility.Collapsed;
                            }
                            catch (Exception ex) { ShowToast(ex.Message); }
                            finally { BusyRing.IsActive = false; }
                        };
                        SearchHost.Children.Add(moreP);
                    }
                }

                if (SearchHost.Children.Count == 0)
                {
                    SearchHost.Children.Add(new TextBlock { Text = "No results found for \"" + q + "\".", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                }
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private void OpenComposerBtn_Click(object sender, RoutedEventArgs e)
        {
            ComposerBox.Text = _storage.Settings.PostDraft ?? "";
            ComposerOverlay.Visibility = Visibility.Visible;
        }

        private async void CloseComposerBtn_Click(object sender, RoutedEventArgs e)
        {
            _storage.Settings.PostDraft = ComposerBox.Text ?? "";
            await _storage.SaveAsync();
            ComposerOverlay.Visibility = Visibility.Collapsed;
            if (!string.IsNullOrWhiteSpace(_storage.Settings.PostDraft)) ShowToast("Post draft saved");
        }

        private async void PublishPostBtn_Click(object sender, RoutedEventArgs e)
        {
            string msg = ComposerBox.Text != null ? ComposerBox.Text.Trim() : "";
            if (string.IsNullOrWhiteSpace(msg)) return;
            ComposerOverlay.Visibility = Visibility.Collapsed;
            BusyRing.IsActive = true;
            try
            {
                await _api.CreateWallPostAsync(msg);
                _storage.Settings.PostDraft = "";
                await _storage.SaveAsync();
                ShowToast("Published to VK wall");
                await LoadFeedAsync(false);
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async void OpenBlacklistBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!_api.HasToken) { ShowToast("Sign in first."); return; }
            DetailTitleTxt.Text = "blacklist";
            DetailHost.Children.Clear();
            CommentInputBar.Visibility = Visibility.Collapsed;
            DetailOverlay.Visibility = Visibility.Visible;
            BusyRing.IsActive = true;
            try
            {
                Grid addBar = new Grid { Margin = new Thickness(0, 0, 0, 14) };
                addBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                addBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                addBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBox banBox = new TextBox { PlaceholderText = "user ID to block...", Background = new SolidColorBrush(Colors.Black), Foreground = WhiteBrush, BorderBrush = LineBrush, BorderThickness = new Thickness(2) };
                Grid.SetColumn(banBox, 0);
                addBar.Children.Add(banBox);
                Button banBtn = new Button { Background = RedBrush, BorderThickness = new Thickness(0), Padding = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Stretch, Content = new TextBlock { Text = "block", FontSize = 13, Foreground = WhiteBrush } };
                banBtn.Click += async (s, ev) =>
                {
                    long bid;
                    if (long.TryParse((banBox.Text ?? "").Trim(), out bid) && bid > 0)
                    {
                        try { await _api.BanUserAsync(bid); ShowToast("Blocked ID " + bid); OpenBlacklistBtn_Click(null, null); }
                        catch (Exception ex) { ShowToast(ex.Message); }
                    }
                };
                Grid.SetColumn(banBtn, 2);
                addBar.Children.Add(banBtn);
                DetailHost.Children.Add(addBar);

                List<VkUser> banned = await _api.GetBannedUsersAsync(200);
                if (banned.Count == 0) DetailHost.Children.Add(new TextBlock { Text = "Blacklist is empty.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                foreach (VkUser u in banned)
                {
                    Grid row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    TextBlock nm = new TextBlock { Text = u.Name + " (ID " + u.Id + ")", FontSize = 15, FontWeight = FontWeights.Light, Foreground = WhiteBrush, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(nm, 0);
                    row.Children.Add(nm);
                    Button ub = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(12, 5, 12, 5), Content = new TextBlock { Text = "unblock", FontSize = 12, Foreground = WhiteBrush } };
                    ub.Click += async (s, ev) => { try { await _api.UnbanUserAsync(u.Id); ShowToast("Unblocked " + u.Name); OpenBlacklistBtn_Click(null, null); } catch (Exception ex) { ShowToast(ex.Message); } };
                    Grid.SetColumn(ub, 1);
                    row.Children.Add(ub);
                    DetailHost.Children.Add(row);
                    DetailHost.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 0, 0, 10) });
                }
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private void OpenSupportBtn_Click(object sender, RoutedEventArgs e)
        {
            DetailTitleTxt.Text = "support & help";
            DetailHost.Children.Clear();
            CommentInputBar.Visibility = Visibility.Collapsed;
            DetailOverlay.Visibility = Visibility.Visible;
            DetailHost.Children.Add(new TextBlock { Text = "METRO VK FOR WINDOWS 10 MOBILE", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 8) });
            DetailHost.Children.Add(new TextBlock { Text = "1. Sign-in: Use VFeed (App ID 4083558) on vkhost.github.io for full feed, photos, docs, alerts, groups, friends, and search access.\n\n2. IP Match: If you sign in on another phone, connect your Lumia through Every Proxy (port 8080) so VK sees the same IP address.\n\n3. Translation: Cyrillic post text and community names are automatically translated to English.\n\n4. VK Server Limits: VK restricts private messages and VK Music audio streams to official VK-approved apps; videos play directly inside Metro VK via MediaElement or the in-app WebView player.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap });
        }

        private void JumpSearchBtn_Click(object sender, RoutedEventArgs e) { MainPivot.SelectedIndex = 10; }
        private void JumpSettingsBtn_Click(object sender, RoutedEventArgs e) { MainPivot.SelectedIndex = 11; }

        private async void OpenVkOAuthBtn_Click(object sender, RoutedEventArgs e)
        {
            string cid = AppIdBox.Text != null ? AppIdBox.Text.Trim() : "4083558";
            _storage.Settings.CustomAppId = cid;
            await _storage.SaveAsync();
            await LaunchGeckoOnDemandAsync(_api.BuildOAuthUrl(cid));
        }

        private async Task CompleteSignInWithTokenAsync(string token)
        {
            BusyRing.IsActive = true;
            try
            {
                _api.SetToken(token);
                VkUser me = await _api.GetCurrentUserAsync();
                _storage.Settings.AccessToken = token;
                _storage.Settings.UserId = me.Id.ToString();
                _storage.Settings.UserName = me.Name;
                _storage.Settings.UserStatus = me.Status ?? "";
                _storage.Settings.CustomAppId = AppIdBox.Text != null ? AppIdBox.Text.Trim() : "4083558";
                if (_storage.Settings.SavedAccounts == null) _storage.Settings.SavedAccounts = new List<VkSavedAccount>();
                _storage.Settings.SavedAccounts.RemoveAll(a => a.UserId == me.Id.ToString());
                _storage.Settings.SavedAccounts.Insert(0, new VkSavedAccount { UserId = me.Id.ToString(), UserName = me.Name, AccessToken = token, AppId = _storage.Settings.CustomAppId });
                await _storage.SaveAsync();
                RenderSavedAccounts();
                TokenBox.Text = "";
                LoginPassBox.Password = "";
                Login2FaBox.Text = "";
                Login2FaPanel.Visibility = Visibility.Collapsed;
                LoginCaptchaPanel.Visibility = Visibility.Collapsed;
                _pendingValidationSid = "";
                _pendingCaptchaSid = "";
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

        private async void SaveTokenBtn_Click(object sender, RoutedEventArgs e)
        {
            string token = VkApiService.ExtractTokenFromInput(TokenBox.Text);
            if (string.IsNullOrWhiteSpace(token)) { ShowToast("Paste a VK redirect URL or token first."); return; }
            await CompleteSignInWithTokenAsync(token);
        }

        private async void DirectSignInBtn_Click(object sender, RoutedEventArgs e)
        {
            string user = LoginUserBox.Text != null ? LoginUserBox.Text.Trim() : "";
            string pass = LoginPassBox.Password ?? "";
            string cid = AppIdBox.Text != null ? AppIdBox.Text.Trim() : "4083558";
            string sec = AppSecretBox.Password ?? "";

            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass))
            {
                ShowToast("Enter your mobile number or email and password.");
                return;
            }
            if (string.IsNullOrWhiteSpace(sec))
            {
                ShowToast("Opening in-app VK ID login...");
                OpenInAppWebLogin(cid);
                return;
            }

            BusyRing.IsActive = true;
            try
            {
                VkDirectAuthResult r = await _api.DirectPasswordLoginAsync(cid, sec, user, pass, Login2FaBox.Text, _pendingCaptchaSid, LoginCaptchaBox.Text);
                if (!string.IsNullOrWhiteSpace(r.AccessToken))
                {
                    await CompleteSignInWithTokenAsync(r.AccessToken);
                    return;
                }
                if (r.Need2Fa)
                {
                    _pendingValidationSid = r.ValidationSid ?? "";
                    Login2FaPanel.Visibility = Visibility.Visible;
                    Login2FaHintTxt.Text = "2FA required (" + (string.IsNullOrWhiteSpace(r.ValidationType) ? "sms/app" : r.ValidationType) + "). Enter code or tap sms.";
                    if (!string.IsNullOrWhiteSpace(r.RedirectUri) && string.IsNullOrWhiteSpace(_pendingValidationSid))
                    {
                        bool launched2Fa = await LaunchGeckoOnDemandAsync(r.RedirectUri);
                        if (!launched2Fa)
                        {
                            AuthWebOverlay.Visibility = Visibility.Visible;
                            AuthWebView.Navigate(new Uri(r.RedirectUri));
                        }
                    }
                    else
                    {
                        ShowToast("Enter your 2FA code and tap sign in again.");
                    }
                    return;
                }
                if (r.NeedCaptcha)
                {
                    _pendingCaptchaSid = r.CaptchaSid ?? "";
                    LoginCaptchaPanel.Visibility = Visibility.Visible;
                    LoginCaptchaBox.Text = "";
                    if (!string.IsNullOrWhiteSpace(r.CaptchaImg))
                        LoginCaptchaImg.Source = new BitmapImage(new Uri(r.CaptchaImg));
                    ShowToast("Enter the captcha and tap sign in again.");
                    return;
                }
                Log("Direct login: " + r.ErrorMessage);
                ShowToast(string.IsNullOrWhiteSpace(r.ErrorMessage) ? "Sign-in failed." : r.ErrorMessage);
            }
            catch (Exception ex) { Log("Direct login err: " + ex.Message); ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async void ResendSmsBtn_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_pendingValidationSid)) { ShowToast("No active 2FA session."); return; }
            bool ok = await _api.RequestSms2FaAsync(_pendingValidationSid);
            ShowToast(ok ? "SMS code requested from VK." : "Could not request SMS.");
        }

        private async void OpenInAppWebLogin(string cid)
        {
            string clientId = string.IsNullOrWhiteSpace(cid) ? "2274003" : cid.Trim();
            string url = _api.BuildOAuthUrl(clientId);
            bool launched = await LaunchGeckoOnDemandAsync(url);
            if (!launched)
            {
                AuthWebOverlay.Visibility = Visibility.Visible;
                AuthWebView.Navigate(new Uri(url));
            }
        }

        private async void InAppWebLoginBtn_Click(object sender, RoutedEventArgs e)
        {
            string cid = AppIdBox.Text != null ? AppIdBox.Text.Trim() : "4083558";
            _storage.Settings.CustomAppId = cid;
            await _storage.SaveAsync();
            OpenInAppWebLogin(cid);
        }

        private void CloseAuthWeb()
        {
            try { AuthWebView.NavigateToString("<html><body style='background:#000'></body></html>"); } catch { }
            AuthWebOverlay.Visibility = Visibility.Collapsed;
        }

        private void CloseAuthWebBtn_Click(object sender, RoutedEventArgs e) { CloseAuthWeb(); }

        private async void AuthWebView_NavigationStarting(WebView sender, WebViewNavigationStartingEventArgs args)
        {
            if (args != null && args.Uri != null && args.Uri.AbsoluteUri.IndexOf("access_token=", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string tok = VkApiService.ExtractTokenFromInput(args.Uri.AbsoluteUri);
                if (!string.IsNullOrWhiteSpace(tok))
                {
                    args.Cancel = true;
                    CloseAuthWeb();
                    await CompleteSignInWithTokenAsync(tok);
                }
            }
        }

        private async void AuthWebView_NavigationCompleted(WebView sender, WebViewNavigationCompletedEventArgs args)
        {
            if (args != null && args.Uri != null && args.Uri.AbsoluteUri.IndexOf("access_token=", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string tok = VkApiService.ExtractTokenFromInput(args.Uri.AbsoluteUri);
                if (!string.IsNullOrWhiteSpace(tok))
                {
                    CloseAuthWeb();
                    await CompleteSignInWithTokenAsync(tok);
                }
            }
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

        private Border BuildAvatar(string url, double size)
        {
            Border b = new Border
            {
                Width = size,
                Height = size,
                Background = new SolidColorBrush(Color.FromArgb(255, 24, 24, 24)),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            if (!string.IsNullOrWhiteSpace(url))
            {
                try { b.Child = new Image { Source = new BitmapImage(new Uri(url)), Stretch = Stretch.UniformToFill }; }
                catch { }
            }
            return b;
        }

        private async void FeedMode_Click(object sender, RoutedEventArgs e)
        {
            Button b = sender as Button;
            _feedMode = b != null && b.Tag != null ? b.Tag.ToString() : "all";
            FeedAllBtn.Background = _feedMode == "all" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            FeedRecBtn.Background = _feedMode == "recommended" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            FeedPhotoBtn.Background = _feedMode == "photos" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            await LoadFeedAsync(false);
        }

        private async void OpenMyProfileBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!_api.HasToken) { MainPivot.SelectedIndex = 11; return; }
            DetailTitleTxt.Text = "my profile";
            DetailHost.Children.Clear();
            CommentInputBar.Visibility = Visibility.Collapsed;
            DetailOverlay.Visibility = Visibility.Visible;
            BusyRing.IsActive = true;
            try
            {
                VkUser me = await _api.GetCurrentUserAsync();
                Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 14) };
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Border av = BuildAvatar(me.PhotoUrl, 72);
                Grid.SetColumn(av, 0);
                hdr.Children.Add(av);
                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock { Text = me.Name, FontSize = 22, FontWeight = FontWeights.Light, Foreground = WhiteBrush });
                if (!string.IsNullOrWhiteSpace(me.Status))
                    info.Children.Add(new TextBlock { Text = me.Status, FontSize = 13, Foreground = SubBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                string meta = (me.IsOnline ? "online" : "offline") + (string.IsNullOrWhiteSpace(me.City) ? "" : "  •  " + me.City);
                info.Children.Add(new TextBlock { Text = meta, FontSize = 12, Foreground = me.IsOnline ? GreenBrush : SubBrush, Margin = new Thickness(0, 2, 0, 0) });
                Grid.SetColumn(info, 1);
                hdr.Children.Add(info);
                DetailHost.Children.Add(hdr);
                DetailHost.Children.Add(new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, 0, 0, 12) });
                DetailHost.Children.Add(new TextBlock { Text = "MY WALL", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 0, 0, 10) });

                Tuple<List<VkPost>, int> myPage = await _api.GetWallPageAsync(me.Id, 100, 0);
                List<VkPost> posts = myPage.Item1;
                int myTotal = myPage.Item2;
                if (posts.Count == 0) DetailHost.Children.Add(new TextBlock { Text = "No posts on your wall yet.", FontSize = 14, FontWeight = FontWeights.Light, Foreground = SubBrush });
                StackPanel myWallHost = new StackPanel();
                foreach (VkPost p in posts) myWallHost.Children.Add(BuildPostBlock(p));
                DetailHost.Children.Add(myWallHost);
                int myOff = 100;
                if (posts.Count > 0 && (myOff < myTotal || posts.Count >= 100))
                {
                    Button moreMy = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderBrush = AccentBrush, BorderThickness = new Thickness(2), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(0, 8, 0, 14), Content = new TextBlock { Text = "load more posts", FontSize = 13, Foreground = WhiteBrush, HorizontalAlignment = HorizontalAlignment.Center } };
                    moreMy.Click += async (s, ev) =>
                    {
                        BusyRing.IsActive = true;
                        try
                        {
                            Tuple<List<VkPost>, int> next = await _api.GetWallPageAsync(me.Id, 100, myOff);
                            myOff += 100;
                            foreach (VkPost np in next.Item1) myWallHost.Children.Add(BuildPostBlock(np));
                            if (next.Item1.Count == 0 || (next.Item2 > 0 && myOff >= next.Item2)) moreMy.Visibility = Visibility.Collapsed;
                        }
                        catch (Exception ex) { ShowToast(ex.Message); }
                        finally { BusyRing.IsActive = false; }
                    };
                    DetailHost.Children.Add(moreMy);
                }
            }
            catch (Exception ex) { ShowToast(ex.Message); }
            finally { BusyRing.IsActive = false; }
        }

        private async void ThemeMode_Click(object sender, RoutedEventArgs e)
        {
            Button b = sender as Button;
            bool light = b != null && b.Tag != null && b.Tag.ToString() == "light";
            _storage.Settings.LightTheme = light;
            await _storage.SaveAsync();
            ApplyTheme(light);
            ShowToast(light ? "WP8 Light theme enabled" : "OLED Dark theme enabled");
        }

        private void ApplyTheme(bool light)
        {
            this.RequestedTheme = light ? ElementTheme.Light : ElementTheme.Dark;
            Color bg = light ? Colors.White : Colors.Black;
            Color barBg = light ? Color.FromArgb(255, 242, 242, 242) : Color.FromArgb(255, 10, 10, 10);
            Color fg = light ? Colors.Black : Colors.White;
            Color line = light ? Color.FromArgb(255, 220, 220, 220) : Color.FromArgb(255, 32, 32, 32);

            this.Background = new SolidColorBrush(bg);
            RootGrid.Background = new SolidColorBrush(bg);
            HeaderGrid.Background = new SolidColorBrush(bg);
            MainPivot.Background = new SolidColorBrush(bg);
            MainPivot.Foreground = new SolidColorBrush(fg);
            AppBarGrid.Background = new SolidColorBrush(barBg);
            HeaderSectionTxt.Foreground = new SolidColorBrush(fg);
            WhiteBrush.Color = fg;
            LineBrush.Color = line;

            ThemeDarkBtn.Background = !light ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            ThemeLightBtn.Background = light ? AccentBrush : new SolidColorBrush(Colors.Transparent);
        }

        private bool ShouldFilterPost(VkPost p)
        {
            if (p == null) return true;
            if (_storage.Settings.BlockAds && p.MarkedAsAds) return true;
            if (!string.IsNullOrWhiteSpace(_storage.Settings.MutedKeywords))
            {
                string hay = ((p.Text ?? "") + " " + (p.AuthorName ?? "") + " " + (p.RepostText ?? "")).ToLowerInvariant();
                string[] parts = _storage.Settings.MutedKeywords.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string raw in parts)
                {
                    string kw = raw.Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(kw) && hay.Contains(kw)) return true;
                }
            }
            return false;
        }

        private async void AutoTranslateBlockAsync(TextBlock target, string originalText)
        {
            try
            {
                string en = await _api.TranslateToEnglishAsync(originalText);
                if (!string.IsNullOrWhiteSpace(en) && en != originalText)
                {
                    target.Text = en;
                }
            }
            catch { }
        }

        private async void AutoTranslateWithToggleAsync(TextBlock target, Button toggleBtn, string originalText)
        {
            try
            {
                string en = await _api.TranslateToEnglishAsync(originalText);
                if (!string.IsNullOrWhiteSpace(en) && en != originalText)
                {
                    target.Text = en;
                    bool showingEn = true;
                    toggleBtn.Visibility = Visibility.Visible;
                    toggleBtn.Click += (s, ev) =>
                    {
                        showingEn = !showingEn;
                        target.Text = showingEn ? en : originalText;
                        ((TextBlock)toggleBtn.Content).Text = showingEn ? "show original" : "show english";
                    };
                }
            }
            catch { }
        }

        private async void VideoFilter_Click(object sender, RoutedEventArgs e)
        {
            Button b = sender as Button;
            _videoFilterMode = b != null && b.Tag != null ? b.Tag.ToString() : "all";
            VidFilterAllBtn.Background = _videoFilterMode == "all" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            VidFilterHdBtn.Background = _videoFilterMode == "hd" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            VidFilterShortBtn.Background = _videoFilterMode == "short" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            VidFilterLongBtn.Background = _videoFilterMode == "long" ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            await LoadVideosAsync(VideoSearchBox.Text);
        }

        private async void PinCommunityBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_activeWallGroup == null) return;
            try
            {
                string tileId = "vk_group_" + _activeWallGroup.Id;
                SecondaryTile tile = new SecondaryTile(
                    tileId,
                    _activeWallGroup.Name,
                    "group=" + _activeWallGroup.Id,
                    new Uri("ms-appx:///Assets/Square150x150Logo.png"),
                    TileSize.Square150x150);
                tile.VisualElements.ShowNameOnSquare150x150Logo = true;
                bool ok = await tile.RequestCreateAsync();
                if (ok) ShowToast("Pinned " + _activeWallGroup.Name + " to Start");
            }
            catch (Exception ex) { ShowToast(ex.Message); }
        }

        private void RefreshPrivacyButtons()
        {
            InvisibleToggleTxt.Text = _storage.Settings.InvisibleMode ? "invisible: on" : "invisible: off";
            InvisibleToggleBtn.Background = _storage.Settings.InvisibleMode ? AccentBrush : new SolidColorBrush(Colors.Transparent);
            AdBlockToggleTxt.Text = _storage.Settings.BlockAds ? "block ads: on" : "block ads: off";
            AdBlockToggleBtn.Background = _storage.Settings.BlockAds ? AccentBrush : new SolidColorBrush(Colors.Transparent);
        }

        private async void InvisibleToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            _storage.Settings.InvisibleMode = !_storage.Settings.InvisibleMode;
            await _storage.SaveAsync();
            RefreshPrivacyButtons();
            ShowToast(_storage.Settings.InvisibleMode ? "Invisible mode ON (stay offline)" : "Invisible mode OFF");
        }

        private async void AdBlockToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            _storage.Settings.BlockAds = !_storage.Settings.BlockAds;
            await _storage.SaveAsync();
            RefreshPrivacyButtons();
            ShowToast(_storage.Settings.BlockAds ? "Sponsored posts hidden" : "Sponsored posts shown");
        }

        private async void SaveMutedKeywordsBtn_Click(object sender, RoutedEventArgs e)
        {
            _storage.Settings.MutedKeywords = MutedKeywordsBox.Text != null ? MutedKeywordsBox.Text.Trim() : "";
            await _storage.SaveAsync();
            ShowToast("Mute keywords saved");
        }

        private async void SavePinBtn_Click(object sender, RoutedEventArgs e)
        {
            string pin = PinSetBox.Text != null ? PinSetBox.Text.Trim() : "";
            if (!string.IsNullOrEmpty(pin) && pin.Length != 4)
            {
                ShowToast("PIN must be 4 digits or empty to disable.");
                return;
            }
            _storage.Settings.PinCode = pin;
            await _storage.SaveAsync();
            ShowToast(string.IsNullOrEmpty(pin) ? "PIN lock disabled" : "4-digit PIN lock saved");
        }

        private void UnlockPinBtn_Click(object sender, RoutedEventArgs e)
        {
            if (PinUnlockBox.Password == (_storage.Settings.PinCode ?? ""))
            {
                PinOverlay.Visibility = Visibility.Collapsed;
                PinUnlockBox.Password = "";
            }
            else
            {
                PinUnlockBox.Password = "";
                ShowToast("Wrong PIN");
            }
        }

        private void RenderSavedAccounts()
        {
            SavedAccountsHost.Children.Clear();
            if (_storage.Settings.SavedAccounts == null || _storage.Settings.SavedAccounts.Count == 0)
            {
                SavedAccountsHost.Children.Add(new TextBlock { Text = "No saved accounts yet.", FontSize = 12, Foreground = SubBrush });
                return;
            }
            foreach (VkSavedAccount acc in _storage.Settings.SavedAccounts)
            {
                VkSavedAccount localAcc = acc;
                Grid row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                bool isCurrent = localAcc.UserId == _storage.Settings.UserId;
                Button swBtn = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Background = isCurrent ? AccentBrush : new SolidColorBrush(Colors.Transparent),
                    BorderBrush = isCurrent ? AccentBrush : LineBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 6, 10, 6),
                    Content = new TextBlock { Text = localAcc.UserName + (isCurrent ? " (active)" : ""), FontSize = 13, Foreground = WhiteBrush }
                };
                swBtn.Click += async (s, ev) =>
                {
                    _storage.Settings.AccessToken = localAcc.AccessToken;
                    _storage.Settings.UserId = localAcc.UserId;
                    _storage.Settings.UserName = localAcc.UserName;
                    _storage.Settings.CustomAppId = localAcc.AppId;
                    await _storage.SaveAsync();
                    _api.SetToken(localAcc.AccessToken);
                    HeaderUserTxt.Text = localAcc.UserName;
                    AccountStatusTxt.Text = "Signed in as " + localAcc.UserName;
                    AppIdBox.Text = localAcc.AppId;
                    RenderSavedAccounts();
                    ShowToast("Switched to " + localAcc.UserName);
                    MainPivot.SelectedIndex = 0;
                    await LoadFeedAsync(false);
                };
                Grid.SetColumn(swBtn, 0);
                row.Children.Add(swBtn);

                Button delBtn = new Button { Background = new SolidColorBrush(Colors.Transparent), BorderBrush = RedBrush, BorderThickness = new Thickness(1), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(6, 0, 0, 0), Content = new TextBlock { Text = "x", FontSize = 12, Foreground = RedBrush } };
                delBtn.Click += async (s, ev) =>
                {
                    _storage.Settings.SavedAccounts.RemoveAll(a => a.UserId == localAcc.UserId);
                    await _storage.SaveAsync();
                    RenderSavedAccounts();
                };
                Grid.SetColumn(delBtn, 1);
                row.Children.Add(delBtn);
                SavedAccountsHost.Children.Add(row);
            }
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
