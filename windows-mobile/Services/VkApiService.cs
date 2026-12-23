using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using VKMetroW10M.Models;
using Windows.Data.Json;

namespace VKMetroW10M.Services
{
    public class VkApiService
    {
        private const string ApiBase = "https://api.vk.com/method/";
        private const string ApiVersion = "5.199";
        private readonly HttpClient _http;
        private readonly HttpClient _mediaHttp;
        private string _token = "";
        private readonly Dictionary<string, string> _translateCache = new Dictionary<string, string>();

        public VkApiService()
        {
            _http = new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(25);
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "VKMetroW10M/0.0.2.17 (Windows 10 Mobile)");

            _mediaHttp = new HttpClient();
            _mediaHttp.Timeout = TimeSpan.FromSeconds(25);
            _mediaHttp.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "VKAndroidApp/5.52-4543 (Android 9; SDK 28; arm64-v8a; Nokia Lumia; en; 1920x1080)");
        }

        public void SetToken(string token) { _token = token != null ? token.Trim() : ""; }
        public bool HasToken { get { return !string.IsNullOrWhiteSpace(_token); } }

        public string BuildOAuthUrl(string appId)
        {
            string cid = string.IsNullOrWhiteSpace(appId) ? "4083558" : appId.Trim();
            return "https://oauth.vk.com/authorize?client_id=" + Uri.EscapeDataString(cid)
                + "&display=mobile&redirect_uri=https://oauth.vk.com/blank.html"
                + "&scope=friends,photos,video,wall,groups,messages,docs,notifications,status,offline&response_type=token&v=" + ApiVersion;
        }

        public async Task<VkDirectAuthResult> DirectPasswordLoginAsync(string appId, string appSecret, string username, string password, string twoFaCode, string captchaSid, string captchaKey)
        {
            VkDirectAuthResult res = new VkDirectAuthResult();
            string cid = string.IsNullOrWhiteSpace(appId) ? "4083558" : appId.Trim();
            List<KeyValuePair<string, string>> form = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("grant_type", "password"),
                new KeyValuePair<string, string>("client_id", cid),
                new KeyValuePair<string, string>("username", username.Trim()),
                new KeyValuePair<string, string>("password", password),
                new KeyValuePair<string, string>("v", ApiVersion),
                new KeyValuePair<string, string>("2fa_supported", "1"),
                new KeyValuePair<string, string>("lang", "en"),
                new KeyValuePair<string, string>("scope", "friends,photos,audio,video,wall,groups,docs,notifications,status,offline")
            };
            if (!string.IsNullOrWhiteSpace(appSecret)) form.Add(new KeyValuePair<string, string>("client_secret", appSecret.Trim()));
            if (!string.IsNullOrWhiteSpace(twoFaCode)) form.Add(new KeyValuePair<string, string>("code", twoFaCode.Trim()));
            if (!string.IsNullOrWhiteSpace(captchaSid) && !string.IsNullOrWhiteSpace(captchaKey))
            {
                form.Add(new KeyValuePair<string, string>("captcha_sid", captchaSid.Trim()));
                form.Add(new KeyValuePair<string, string>("captcha_key", captchaKey.Trim()));
            }

            HttpResponseMessage resp;
            try { resp = await _http.PostAsync("https://oauth.vk.com/token", new FormUrlEncodedContent(form)); }
            catch { resp = await _http.PostAsync("https://oauth.vk.ru/token", new FormUrlEncodedContent(form)); }
            string body = await resp.Content.ReadAsStringAsync();
            JsonObject root;
            if (!JsonObject.TryParse(body, out root))
            {
                res.ErrorMessage = "Unexpected response from VK auth server (" + (int)resp.StatusCode + ").";
                return res;
            }
            string tok = GetStr(root, "access_token");
            if (!string.IsNullOrWhiteSpace(tok))
            {
                res.AccessToken = tok;
                res.UserId = GetLong(root, "user_id").ToString();
                return res;
            }
            string err = GetStr(root, "error");
            if (err == "need_validation")
            {
                res.Need2Fa = true;
                res.ValidationSid = GetStr(root, "validation_sid");
                res.ValidationType = GetStr(root, "validation_type");
                res.RedirectUri = GetStr(root, "redirect_uri");
                res.ErrorMessage = GetStr(root, "error_description");
                return res;
            }
            if (err == "need_captcha")
            {
                res.NeedCaptcha = true;
                res.CaptchaSid = GetStr(root, "captcha_sid");
                res.CaptchaImg = GetStr(root, "captcha_img");
                res.ErrorMessage = "Please enter the captcha shown below.";
                return res;
            }
            string desc = GetStr(root, "error_description");
            res.ErrorMessage = string.IsNullOrWhiteSpace(desc) ? ("VK auth error: " + err) : desc;
            return res;
        }

        public async Task<bool> RequestSms2FaAsync(string validationSid)
        {
            if (string.IsNullOrWhiteSpace(validationSid)) return false;
            try
            {
                string url = "https://api.vk.ru/method/auth.validatePhone?sid=" + Uri.EscapeDataString(validationSid) + "&v=" + ApiVersion + "&lang=en";
                HttpResponseMessage resp = await _http.GetAsync(url);
                return resp.IsSuccessStatusCode;
            }
            catch { return false; }
        }

        public static string ExtractTokenFromInput(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            int idx = s.IndexOf("access_token=", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                string part = s.Substring(idx + 13);
                int amp = part.IndexOf('&');
                return amp >= 0 ? part.Substring(0, amp).Trim() : part.Trim();
            }
            return s;
        }

        public static string CleanVkMarkup(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return Regex.Replace(text, @"\[(?:club|id|public|event)\d+\|([^\]]+)\]", "$1");
        }

        public static bool HasCyrillic(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text)
            {
                if (c >= '\u0400' && c <= '\u04FF') return true;
            }
            return false;
        }

        public async Task<string> TranslateToEnglishAsync(string rawText)
        {
            string text = CleanVkMarkup(rawText);
            if (string.IsNullOrWhiteSpace(text) || !HasCyrillic(text)) return text;
            if (_translateCache.ContainsKey(text)) return _translateCache[text];
            try
            {
                string chunk = text.Length > 1200 ? text.Substring(0, 1200) : text;
                string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=en&dt=t&q=" + Uri.EscapeDataString(chunk);
                HttpResponseMessage resp = await _http.GetAsync(url);
                if (!resp.IsSuccessStatusCode) return text;
                string body = await resp.Content.ReadAsStringAsync();
                JsonArray root;
                if (!JsonArray.TryParse(body, out root) || root.Count == 0 || root[0].ValueType != JsonValueType.Array) return text;
                JsonArray segments = root[0].GetArray();
                StringBuilder sb = new StringBuilder();
                foreach (IJsonValue seg in segments)
                {
                    if (seg.ValueType == JsonValueType.Array && seg.GetArray().Count > 0 && seg.GetArray()[0].ValueType == JsonValueType.String)
                    {
                        sb.Append(seg.GetArray()[0].GetString());
                    }
                }
                string translated = sb.ToString().Trim();
                if (!string.IsNullOrEmpty(translated))
                {
                    _translateCache[text] = translated;
                    return translated;
                }
            }
            catch { }
            return text;
        }

        private async Task<IJsonValue> CallAsync(string method, Dictionary<string, string> args, bool useMediaUa = false)
        {
            if (string.IsNullOrWhiteSpace(_token)) throw new Exception("Not signed in. Paste your VK token in Settings.");
            List<KeyValuePair<string, string>> form = new List<KeyValuePair<string, string>>();
            if (args != null)
            {
                foreach (KeyValuePair<string, string> kv in args)
                {
                    if (kv.Value != null) form.Add(kv);
                }
            }
            form.Add(new KeyValuePair<string, string>("access_token", _token));
            form.Add(new KeyValuePair<string, string>("lang", "en"));
            form.Add(new KeyValuePair<string, string>("v", ApiVersion));

            HttpClient client = useMediaUa ? _mediaHttp : _http;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                HttpResponseMessage resp;
                try { resp = await client.PostAsync(ApiBase + method, new FormUrlEncodedContent(form)); }
                catch { resp = await client.PostAsync("https://api.vk.ru/method/" + method, new FormUrlEncodedContent(form)); }
                string body = await resp.Content.ReadAsStringAsync();
                JsonObject root;
                if (!JsonObject.TryParse(body, out root)) throw new Exception("Invalid JSON from VK (" + (int)resp.StatusCode + ").");
                if (root.ContainsKey("error") && root["error"].ValueType == JsonValueType.Object)
                {
                    JsonObject err = root["error"].GetObject();
                    int code = GetInt(err, "error_code");
                    string msg = GetStr(err, "error_msg");
                    if (code == 6 && attempt < 2)
                    {
                        await Task.Delay(450 * (attempt + 1));
                        continue;
                    }
                    throw new Exception("VK API error " + code + ": " + msg);
                }
                if (!root.ContainsKey("response")) throw new Exception("VK response missing payload.");
                return root["response"];
            }
            throw new Exception("VK API rate limit exceeded. Try again.");
        }

        public async Task<VkUser> GetUserByIdAsync(long userId)
        {
            IJsonValue val = await CallAsync("users.get", new Dictionary<string, string>
            {
                { "user_ids", userId.ToString() },
                { "fields", "photo_100,photo_200,online,status,city,bdate" }
            });
            List<VkUser> list = ParseUsersFromResponse(val);
            return list.Count > 0 ? list[0] : new VkUser { Id = userId, Name = "VK User #" + userId };
        }

        public async Task<VkUser> GetCurrentUserAsync()
        {
            IJsonValue val = await CallAsync("users.get", new Dictionary<string, string> { { "fields", "photo_100,online,status,city" } });
            if (val.ValueType == JsonValueType.Array && val.GetArray().Count > 0)
            {
                JsonObject o = val.GetArray()[0].GetObject();
                return ParseUser(o);
            }
            throw new Exception("Could not load VK profile.");
        }

        public async Task<string> GetStatusAsync()
        {
            IJsonValue val = await CallAsync("status.get", null);
            return val.ValueType == JsonValueType.Object ? GetStr(val.GetObject(), "text") : "";
        }

        public async Task SetStatusAsync(string text)
        {
            await CallAsync("status.set", new Dictionary<string, string> { { "text", text ?? "" } });
        }

        public async Task SetOnlineAsync()
        {
            await CallAsync("account.setOnline", null);
        }

        public async Task<Tuple<List<VkPost>, string>> GetNewsfeedByModeAsync(string mode, string startFrom, int count)
        {
            string method = mode == "recommended" ? "newsfeed.getRecommended" : "newsfeed.get";
            Dictionary<string, string> args = new Dictionary<string, string> { { "count", count.ToString() } };
            if (mode == "photos") args["filters"] = "photo,wall_photo";
            else if (mode != "recommended") args["filters"] = "post";
            if (!string.IsNullOrWhiteSpace(startFrom)) args["start_from"] = startFrom;
            IJsonValue val = await CallAsync(method, args);
            JsonObject obj = val.GetObject();
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkPost> posts = new List<VkPost>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    posts.Add(ParsePost(iv.GetObject(), authors));
                }
            }
            return Tuple.Create(posts, GetStr(obj, "next_from"));
        }

        public async Task<Tuple<List<VkPost>, string>> GetNewsfeedAsync(string startFrom, int count)
        {
            Dictionary<string, string> args = new Dictionary<string, string>
            {
                { "filters", "post" },
                { "count", count.ToString() }
            };
            if (!string.IsNullOrWhiteSpace(startFrom)) args["start_from"] = startFrom;
            IJsonValue val = await CallAsync("newsfeed.get", args);
            JsonObject obj = val.GetObject();
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkPost> posts = new List<VkPost>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    posts.Add(ParsePost(iv.GetObject(), authors));
                }
            }
            return Tuple.Create(posts, GetStr(obj, "next_from"));
        }

        public async Task<List<VkPost>> GetAggregatedWallFeedAsync(int maxGroups, int postsPerSource)
        {
            List<VkPost> combined = new List<VkPost>();
            List<VkGroup> groups = new List<VkGroup>();
            try { groups = await GetGroupsAsync("", maxGroups); }
            catch { }

            int fetched = 0;
            foreach (VkGroup g in groups)
            {
                if (fetched >= maxGroups) break;
                try
                {
                    await Task.Delay(350);
                    List<VkPost> gp = await GetWallAsync(-g.Id, postsPerSource);
                    combined.AddRange(gp);
                }
                catch { }
                fetched++;
            }

            try
            {
                await Task.Delay(350);
                List<VkUser> friends = await GetFriendsAsync(4);
                foreach (VkUser f in friends)
                {
                    try
                    {
                        await Task.Delay(350);
                        List<VkPost> fp = await GetWallAsync(f.Id, 2);
                        combined.AddRange(fp);
                    }
                    catch { }
                }
            }
            catch { }

            combined.Sort((a, b) => b.DateUnix.CompareTo(a.DateUnix));
            return combined;
        }

        public async Task<Tuple<List<VkPost>, int>> GetWallPageAsync(long ownerId, int count, int offset = 0)
        {
            IJsonValue val = await CallAsync("wall.get", new Dictionary<string, string>
            {
                { "owner_id", ownerId.ToString() },
                { "filter", "all" },
                { "extended", "1" },
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            });
            JsonObject obj = val.GetObject();
            int totalCount = GetInt(obj, "count");
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkPost> posts = new List<VkPost>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) posts.Add(ParsePost(iv.GetObject(), authors));
                }
            }
            return new Tuple<List<VkPost>, int>(posts, totalCount);
        }

        public async Task<List<VkPost>> GetWallAsync(long ownerId, int count, int offset = 0)
        {
            Tuple<List<VkPost>, int> page = await GetWallPageAsync(ownerId, count, offset);
            return page.Item1;
        }

        public async Task<long> CreateWallPostAsync(string message)
        {
            IJsonValue val = await CallAsync("wall.post", new Dictionary<string, string> { { "message", message } });
            return val.ValueType == JsonValueType.Object ? GetLong(val.GetObject(), "post_id") : 0;
        }

        public async Task<int> ToggleLikeAsync(VkPost post)
        {
            string method = post.UserLiked ? "likes.delete" : "likes.add";
            IJsonValue val = await CallAsync(method, new Dictionary<string, string>
            {
                { "type", "post" },
                { "owner_id", post.OwnerId.ToString() },
                { "item_id", post.PostId.ToString() }
            });
            int likes = val.ValueType == JsonValueType.Object ? GetInt(val.GetObject(), "likes") : post.LikesCount;
            post.UserLiked = !post.UserLiked;
            post.LikesCount = likes;
            return likes;
        }

        public async Task<int> RepostAsync(VkPost post, string comment)
        {
            Dictionary<string, string> args = new Dictionary<string, string>
            {
                { "object", "wall" + post.OwnerId + "_" + post.PostId }
            };
            if (!string.IsNullOrWhiteSpace(comment)) args["message"] = comment;
            IJsonValue val = await CallAsync("wall.repost", args);
            return val.ValueType == JsonValueType.Object ? GetInt(val.GetObject(), "reposts_count") : post.RepostsCount + 1;
        }

        public async Task<List<VkComment>> GetCommentsAsync(long ownerId, long postId, int count, int offset = 0)
        {
            IJsonValue val = await CallAsync("wall.getComments", new Dictionary<string, string>
            {
                { "owner_id", ownerId.ToString() },
                { "post_id", postId.ToString() },
                { "extended", "1" },
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            });
            JsonObject obj = val.GetObject();
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkComment> list = new List<VkComment>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    long fromId = GetLong(o, "from_id");
                    VkComment c = new VkComment
                    {
                        Id = GetLong(o, "id"),
                        FromId = fromId,
                        DateUnix = GetLong(o, "date"),
                        Text = GetStr(o, "text")
                    };
                    c.AuthorName = authors.ContainsKey(fromId) ? authors[fromId].Item1 : ("ID " + fromId);
                    list.Add(c);
                }
            }
            return list;
        }

        public async Task CreateCommentAsync(long ownerId, long postId, string message)
        {
            await CallAsync("wall.createComment", new Dictionary<string, string>
            {
                { "owner_id", ownerId.ToString() },
                { "post_id", postId.ToString() },
                { "message", message }
            });
        }

        public async Task AddPostToFaveAsync(long ownerId, long postId)
        {
            await CallAsync("fave.addPost", new Dictionary<string, string>
            {
                { "owner_id", ownerId.ToString() },
                { "id", postId.ToString() }
            });
        }

        public async Task<List<VkPost>> GetFavePostsAsync(int count, int offset = 0)
        {
            IJsonValue val = await CallAsync("fave.get", new Dictionary<string, string>
            {
                { "item_type", "post" },
                { "extended", "1" },
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            });
            JsonObject obj = val.GetObject();
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkPost> posts = new List<VkPost>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject wrap = iv.GetObject();
                    if (wrap.ContainsKey("post") && wrap["post"].ValueType == JsonValueType.Object)
                        posts.Add(ParsePost(wrap["post"].GetObject(), authors));
                }
            }
            return posts;
        }

        public async Task<List<VkConversation>> GetConversationsAsync(int count)
        {
            IJsonValue val = await CallAsync("messages.getConversations", new Dictionary<string, string>
            {
                { "extended", "1" },
                { "count", count.ToString() }
            });
            JsonObject obj = val.GetObject();
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            Dictionary<long, bool> onlineMap = BuildOnlineMap(obj);
            List<VkConversation> list = new List<VkConversation>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject wrap = iv.GetObject();
                    if (!wrap.ContainsKey("conversation") || wrap["conversation"].ValueType != JsonValueType.Object) continue;
                    JsonObject conv = wrap["conversation"].GetObject();
                    long peerId = conv.ContainsKey("peer") && conv["peer"].ValueType == JsonValueType.Object ? GetLong(conv["peer"].GetObject(), "id") : 0;
                    VkConversation c = new VkConversation
                    {
                        PeerId = peerId,
                        UnreadCount = GetInt(conv, "unread_count"),
                        IsOnline = onlineMap.ContainsKey(peerId) && onlineMap[peerId]
                    };
                    if (conv.ContainsKey("chat_settings") && conv["chat_settings"].ValueType == JsonValueType.Object)
                        c.Title = GetStr(conv["chat_settings"].GetObject(), "title");
                    if (string.IsNullOrWhiteSpace(c.Title) && authors.ContainsKey(peerId))
                    {
                        c.Title = authors[peerId].Item1;
                        c.PhotoUrl = authors[peerId].Item2;
                    }
                    if (string.IsNullOrWhiteSpace(c.Title)) c.Title = "Chat " + peerId;
                    if (wrap.ContainsKey("last_message") && wrap["last_message"].ValueType == JsonValueType.Object)
                    {
                        JsonObject lm = wrap["last_message"].GetObject();
                        c.LastText = GetStr(lm, "text");
                        if (string.IsNullOrWhiteSpace(c.LastText)) c.LastText = "[Attachment]";
                        c.LastDateUnix = GetLong(lm, "date");
                    }
                    list.Add(c);
                }
            }
            return list;
        }

        public async Task<List<VkMessage>> GetHistoryAsync(long peerId, int count)
        {
            IJsonValue val = await CallAsync("messages.getHistory", new Dictionary<string, string>
            {
                { "peer_id", peerId.ToString() },
                { "extended", "1" },
                { "count", count.ToString() }
            });
            JsonObject obj = val.GetObject();
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkMessage> msgs = new List<VkMessage>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    long fromId = GetLong(o, "from_id");
                    string att = "";
                    if (o.ContainsKey("attachments") && o["attachments"].ValueType == JsonValueType.Array && o["attachments"].GetArray().Count > 0)
                    {
                        att = "[" + o["attachments"].GetArray().Count + " attachment(s)]";
                    }
                    VkMessage m = new VkMessage
                    {
                        Id = GetLong(o, "id"),
                        FromId = fromId,
                        SenderName = authors.ContainsKey(fromId) ? authors[fromId].Item1 : ("ID " + fromId),
                        IsOutgoing = GetInt(o, "out") == 1,
                        Text = GetStr(o, "text"),
                        AttachmentSummary = att,
                        DateUnix = GetLong(o, "date")
                    };
                    msgs.Add(m);
                }
            }
            msgs.Reverse();
            return msgs;
        }

        public async Task MarkAsReadAsync(long peerId)
        {
            await CallAsync("messages.markAsRead", new Dictionary<string, string> { { "peer_id", peerId.ToString() } });
        }

        public async Task SendMessageAsync(long peerId, string text)
        {
            int rnd = new Random().Next(100000, 999999999);
            await CallAsync("messages.send", new Dictionary<string, string>
            {
                { "peer_id", peerId.ToString() },
                { "random_id", rnd.ToString() },
                { "message", text }
            });
        }

        public async Task<List<VkUser>> GetFriendsAsync(int count)
        {
            IJsonValue val = await CallAsync("friends.get", new Dictionary<string, string>
            {
                { "order", "hints" },
                { "fields", "photo_100,online,status,city,bdate" },
                { "count", count.ToString() }
            });
            return ParseUsersFromResponse(val);
        }

        public async Task<List<VkUser>> GetFriendRequestsAsync(int count)
        {
            IJsonValue val = await CallAsync("friends.getRequests", new Dictionary<string, string>
            {
                { "extended", "1" },
                { "count", count.ToString() }
            });
            JsonObject obj = val.GetObject();
            List<long> ids = new List<long>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) ids.Add(GetLong(iv.GetObject(), "user_id"));
                    else if (iv.ValueType == JsonValueType.Number) ids.Add((long)iv.GetNumber());
                }
            }
            if (ids.Count == 0) return new List<VkUser>();
            IJsonValue uval = await CallAsync("users.get", new Dictionary<string, string>
            {
                { "user_ids", string.Join(",", ids) },
                { "fields", "photo_100,online,status,city" }
            });
            List<VkUser> users = new List<VkUser>();
            if (uval.ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in uval.GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) users.Add(ParseUser(iv.GetObject()));
                }
            }
            return users;
        }

        public async Task AcceptFriendAsync(long userId)
        {
            await CallAsync("friends.add", new Dictionary<string, string> { { "user_id", userId.ToString() } });
        }

        public async Task DeclineFriendAsync(long userId)
        {
            await CallAsync("friends.delete", new Dictionary<string, string> { { "user_id", userId.ToString() } });
        }

        private VkVideo ParseVideoObject(JsonObject o)
        {
            VkVideo v = new VkVideo
            {
                OwnerId = GetLong(o, "owner_id"),
                VideoId = GetLong(o, "id"),
                AccessKey = GetStr(o, "access_key"),
                Title = GetStr(o, "title"),
                PlayerUrl = GetStr(o, "player"),
                DurationSec = GetInt(o, "duration"),
                Views = GetInt(o, "views")
            };
            if (o.ContainsKey("image") && o["image"].ValueType == JsonValueType.Array && o["image"].GetArray().Count > 0)
            {
                JsonArray imgs = o["image"].GetArray();
                if (imgs[imgs.Count - 1].ValueType == JsonValueType.Object)
                    v.ThumbUrl = GetStr(imgs[imgs.Count - 1].GetObject(), "url");
            }
            if (o.ContainsKey("files") && o["files"].ValueType == JsonValueType.Object)
            {
                JsonObject f = o["files"].GetObject();
                string[,] ordered = new string[,]
                {
                    { "mp4_1080", "1080p" },
                    { "mp4_720", "720p" },
                    { "mp4_480", "480p" },
                    { "mp4_360", "360p" },
                    { "mp4_240", "240p" },
                    { "hls", "HLS" },
                    { "mp4_1440", "1440p" },
                    { "mp4_2160", "4K" }
                };
                for (int i = 0; i < ordered.GetLength(0); i++)
                {
                    string k = ordered[i, 0];
                    string label = ordered[i, 1];
                    string u = GetStr(f, k);
                    if (!string.IsNullOrWhiteSpace(u))
                    {
                        v.StreamUrls[label] = u;
                        if (string.IsNullOrWhiteSpace(v.DirectMp4Url)) v.DirectMp4Url = u;
                    }
                }
            }
            return v;
        }

        public async Task<List<VkVideo>> GetVideosAsync(string query, int count, string filterMode = "all", int offset = 0)
        {
            string method = string.IsNullOrWhiteSpace(query) ? "video.get" : "video.search";
            Dictionary<string, string> args = new Dictionary<string, string> { { "count", count.ToString() }, { "offset", offset.ToString() } };
            if (!string.IsNullOrWhiteSpace(query))
            {
                args["q"] = query;
                if (filterMode == "hd") args["hd"] = "1";
                else if (filterMode == "short") args["filters"] = "short";
                else if (filterMode == "long") args["filters"] = "long";
            }
            IJsonValue val = await CallAsync(method, args, true);
            JsonObject obj = val.GetObject();
            List<VkVideo> list = new List<VkVideo>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) list.Add(ParseVideoObject(iv.GetObject()));
                }
            }
            return list;
        }

        public async Task<Tuple<List<VkVideo>, int>> GetOwnerVideosAsync(long ownerId, int count, int offset = 0)
        {
            IJsonValue val = await CallAsync("video.get", new Dictionary<string, string>
            {
                { "owner_id", ownerId.ToString() },
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            }, true);
            JsonObject obj = val.GetObject();
            int total = GetInt(obj, "count");
            List<VkVideo> list = new List<VkVideo>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) list.Add(ParseVideoObject(iv.GetObject()));
                }
            }
            return new Tuple<List<VkVideo>, int>(list, total);
        }

        public async Task<List<VkAlbum>> GetVideoAlbumsAsync(int count)
        {
            IJsonValue val = await CallAsync("video.getAlbums", new Dictionary<string, string>
            {
                { "count", count.ToString() }
            }, true);
            List<VkAlbum> list = new List<VkAlbum>();
            if (val.ValueType != JsonValueType.Object) return list;
            JsonObject obj = val.GetObject();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    list.Add(new VkAlbum
                    {
                        Id = GetLong(o, "id"),
                        Title = GetStr(o, "title"),
                        Size = GetInt(o, "count")
                    });
                }
            }
            return list;
        }

        public async Task<List<VkVideo>> GetVideosByAlbumAsync(long albumId, int count, int offset = 0)
        {
            Dictionary<string, string> args = new Dictionary<string, string> { { "count", count.ToString() }, { "offset", offset.ToString() } };
            if (albumId != 0) args["album_id"] = albumId.ToString();
            IJsonValue val = await CallAsync("video.get", args, true);
            JsonObject obj = val.GetObject();
            List<VkVideo> list = new List<VkVideo>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) list.Add(ParseVideoObject(iv.GetObject()));
                }
            }
            return list;
        }

        public async Task<VkVideo> GetSingleVideoAsync(long ownerId, long videoId, string accessKey = "")
        {
            string vidParam = string.IsNullOrWhiteSpace(accessKey)
                ? (ownerId + "_" + videoId)
                : (ownerId + "_" + videoId + "_" + accessKey);
            IJsonValue val = await CallAsync("video.get", new Dictionary<string, string>
            {
                { "videos", vidParam }
            }, true);
            JsonObject obj = val.GetObject();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array && obj["items"].GetArray().Count > 0)
            {
                if (obj["items"].GetArray()[0].ValueType == JsonValueType.Object)
                    return ParseVideoObject(obj["items"].GetArray()[0].GetObject());
            }
            return null;
        }

        private VkAudio ParseAudioObject(JsonObject o)
        {
            return new VkAudio
            {
                OwnerId = GetLong(o, "owner_id"),
                AudioId = GetLong(o, "id"),
                AccessKey = GetStr(o, "access_key"),
                Artist = GetStr(o, "artist"),
                Title = GetStr(o, "title"),
                DurationSec = GetInt(o, "duration"),
                Url = GetStr(o, "url")
            };
        }

        public async Task<Tuple<List<VkAudio>, int>> GetAudioAsync(long? ownerId, int count, int offset = 0)
        {
            Dictionary<string, string> args = new Dictionary<string, string>
            {
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            };
            if (ownerId.HasValue) args["owner_id"] = ownerId.Value.ToString();
            IJsonValue val = await CallAsync("audio.get", args, true);
            JsonObject obj = val.GetObject();
            int total = GetInt(obj, "count");
            List<VkAudio> list = new List<VkAudio>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) list.Add(ParseAudioObject(iv.GetObject()));
                }
            }
            return new Tuple<List<VkAudio>, int>(list, total);
        }

        public async Task<Tuple<List<VkAudio>, int>> SearchAudioAsync(string query, int count, int offset = 0)
        {
            IJsonValue val = await CallAsync("audio.search", new Dictionary<string, string>
            {
                { "q", query },
                { "auto_complete", "1" },
                { "sort", "2" },
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            }, true);
            JsonObject obj = val.GetObject();
            int total = GetInt(obj, "count");
            List<VkAudio> list = new List<VkAudio>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) list.Add(ParseAudioObject(iv.GetObject()));
                }
            }
            return new Tuple<List<VkAudio>, int>(list, total);
        }

        public async Task<VkAudio> GetAudioByIdAsync(long ownerId, long audioId, string accessKey = "")
        {
            string audParam = string.IsNullOrWhiteSpace(accessKey)
                ? (ownerId + "_" + audioId)
                : (ownerId + "_" + audioId + "_" + accessKey);
            IJsonValue val = await CallAsync("audio.getById", new Dictionary<string, string>
            {
                { "audios", audParam }
            }, true);
            if (val.ValueType == JsonValueType.Array && val.GetArray().Count > 0 && val.GetArray()[0].ValueType == JsonValueType.Object)
                return ParseAudioObject(val.GetArray()[0].GetObject());
            return null;
        }

        public async Task VotePollAsync(long ownerId, long pollId, long answerId)
        {
            await CallAsync("polls.addVote", new Dictionary<string, string>
            {
                { "owner_id", ownerId.ToString() },
                { "poll_id", pollId.ToString() },
                { "answer_ids", answerId.ToString() }
            });
        }

        public async Task AddVideoToMyVideosAsync(long ownerId, long videoId)
        {
            await CallAsync("video.add", new Dictionary<string, string>
            {
                { "owner_id", ownerId.ToString() },
                { "video_id", videoId.ToString() }
            });
        }

        public async Task<Tuple<List<VkPost>, int>> SearchWallPageAsync(long ownerId, string query, int count, int offset = 0)
        {
            IJsonValue val = await CallAsync("wall.search", new Dictionary<string, string>
            {
                { "owner_id", ownerId.ToString() },
                { "query", query },
                { "extended", "1" },
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            });
            JsonObject obj = val.GetObject();
            int total = GetInt(obj, "count");
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkPost> posts = new List<VkPost>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) posts.Add(ParsePost(iv.GetObject(), authors));
                }
            }
            return new Tuple<List<VkPost>, int>(posts, total);
        }

        public async Task<List<VkPost>> SearchWallAsync(long ownerId, string query, int count, int offset = 0)
        {
            Tuple<List<VkPost>, int> page = await SearchWallPageAsync(ownerId, query, count, offset);
            return page.Item1;
        }

        public async Task IgnoreNewsSourceAsync(long ownerId, long postId)
        {
            await CallAsync("newsfeed.ignoreItem", new Dictionary<string, string>
            {
                { "type", "wall" },
                { "owner_id", ownerId.ToString() },
                { "item_id", postId.ToString() }
            });
        }

        public async Task<List<VkUser>> GetBannedUsersAsync(int count)
        {
            IJsonValue val = await CallAsync("account.getBanned", new Dictionary<string, string> { { "count", count.ToString() } });
            List<VkUser> list = new List<VkUser>();
            if (val.ValueType != JsonValueType.Object) return list;
            JsonObject obj = val.GetObject();
            if (obj.ContainsKey("profiles") && obj["profiles"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["profiles"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) list.Add(ParseUser(iv.GetObject()));
                }
            }
            return list;
        }

        public async Task BanUserAsync(long ownerId)
        {
            await CallAsync("account.ban", new Dictionary<string, string> { { "owner_id", ownerId.ToString() } });
        }

        public async Task UnbanUserAsync(long ownerId)
        {
            await CallAsync("account.unban", new Dictionary<string, string> { { "owner_id", ownerId.ToString() } });
        }

        public async Task<List<VkAlbum>> GetPhotoAlbumsAsync(int count)
        {
            IJsonValue val = await CallAsync("photos.getAlbums", new Dictionary<string, string>
            {
                { "need_covers", "1" },
                { "count", count.ToString() }
            });
            JsonObject obj = val.GetObject();
            List<VkAlbum> list = new List<VkAlbum>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    list.Add(new VkAlbum
                    {
                        Id = GetLong(o, "id"),
                        Title = GetStr(o, "title"),
                        Size = GetInt(o, "size"),
                        ThumbUrl = GetStr(o, "thumb_src")
                    });
                }
            }
            return list;
        }

        public async Task<List<VkPhoto>> GetPhotosAsync(long albumId, int count, int offset = 0)
        {
            IJsonValue val;
            if (albumId > 0)
            {
                val = await CallAsync("photos.get", new Dictionary<string, string>
                {
                    { "album_id", albumId.ToString() },
                    { "rev", "1" },
                    { "count", count.ToString() },
                    { "offset", offset.ToString() }
                });
            }
            else
            {
                val = await CallAsync("photos.getAll", new Dictionary<string, string> { { "count", count.ToString() }, { "offset", offset.ToString() } });
            }
            JsonObject obj = val.GetObject();
            List<VkPhoto> list = new List<VkPhoto>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    Tuple<string, string> urls = ExtractPhotoUrls(o);
                    list.Add(new VkPhoto
                    {
                        OwnerId = GetLong(o, "owner_id"),
                        PhotoId = GetLong(o, "id"),
                        ThumbUrl = urls.Item1,
                        FullUrl = urls.Item2,
                        Caption = GetStr(o, "text"),
                        DateUnix = GetLong(o, "date")
                    });
                }
            }
            return list;
        }

        public async Task<Tuple<List<VkPhoto>, int>> GetOwnerPhotosAsync(long ownerId, int count, int offset = 0)
        {
            IJsonValue val;
            try
            {
                val = await CallAsync("photos.getAll", new Dictionary<string, string>
                {
                    { "owner_id", ownerId.ToString() },
                    { "count", count.ToString() },
                    { "offset", offset.ToString() }
                });
            }
            catch
            {
                val = await CallAsync("photos.get", new Dictionary<string, string>
                {
                    { "owner_id", ownerId.ToString() },
                    { "album_id", "wall" },
                    { "rev", "1" },
                    { "count", count.ToString() },
                    { "offset", offset.ToString() }
                });
            }
            JsonObject obj = val.GetObject();
            int total = GetInt(obj, "count");
            List<VkPhoto> list = new List<VkPhoto>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    Tuple<string, string> urls = ExtractPhotoUrls(o);
                    list.Add(new VkPhoto
                    {
                        OwnerId = GetLong(o, "owner_id"),
                        PhotoId = GetLong(o, "id"),
                        ThumbUrl = urls.Item1,
                        FullUrl = urls.Item2,
                        Caption = GetStr(o, "text"),
                        DateUnix = GetLong(o, "date")
                    });
                }
            }
            return new Tuple<List<VkPhoto>, int>(list, total);
        }

        public async Task<List<VkGroup>> GetGroupsAsync(string query, int count, int offset = 0)
        {
            string method = string.IsNullOrWhiteSpace(query) ? "groups.get" : "groups.search";
            Dictionary<string, string> args = new Dictionary<string, string> { { "count", count.ToString() }, { "offset", offset.ToString() } };
            if (string.IsNullOrWhiteSpace(query)) { args["extended"] = "1"; args["fields"] = "members_count"; }
            else { args["q"] = query; }
            IJsonValue val = await CallAsync(method, args);
            JsonObject obj = val.GetObject();
            List<VkGroup> list = new List<VkGroup>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    list.Add(new VkGroup
                    {
                        Id = GetLong(o, "id"),
                        Name = GetStr(o, "name"),
                        ScreenName = GetStr(o, "screen_name"),
                        PhotoUrl = GetStr(o, "photo_100"),
                        MembersCount = GetInt(o, "members_count"),
                        IsMember = GetInt(o, "is_member") == 1 || string.IsNullOrWhiteSpace(query)
                    });
                }
            }
            return list;
        }

        public async Task ToggleGroupMembershipAsync(VkGroup g)
        {
            string method = g.IsMember ? "groups.leave" : "groups.join";
            await CallAsync(method, new Dictionary<string, string> { { "group_id", g.Id.ToString() } });
            g.IsMember = !g.IsMember;
        }

        public async Task<List<VkDoc>> GetDocsAsync(int count)
        {
            IJsonValue val = await CallAsync("docs.get", new Dictionary<string, string> { { "count", count.ToString() } });
            JsonObject obj = val.GetObject();
            List<VkDoc> list = new List<VkDoc>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    list.Add(new VkDoc
                    {
                        Id = GetLong(o, "id"),
                        OwnerId = GetLong(o, "owner_id"),
                        Title = GetStr(o, "title"),
                        Ext = GetStr(o, "ext"),
                        SizeBytes = GetLong(o, "size"),
                        Url = GetStr(o, "url"),
                        DateUnix = GetLong(o, "date")
                    });
                }
            }
            return list;
        }

        public async Task<Tuple<List<VkNotification>, string>> GetNotificationsPagedAsync(string startFrom, int count)
        {
            Dictionary<string, string> args = new Dictionary<string, string> { { "count", count.ToString() } };
            if (!string.IsNullOrWhiteSpace(startFrom)) args["start_from"] = startFrom;
            IJsonValue val = await CallAsync("notifications.get", args);
            JsonObject obj = val.GetObject();
            string nextFrom = GetStr(obj, "next_from");
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkNotification> list = new List<VkNotification>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    string type = GetStr(o, "type");
                    long date = GetLong(o, "date");
                    string summary = type.Replace("_", " ");
                    if (o.ContainsKey("feedback") && o["feedback"].ValueType == JsonValueType.Object)
                    {
                        JsonObject fb = o["feedback"].GetObject();
                        string t = GetStr(fb, "text");
                        long fid = GetLong(fb, "from_id");
                        string who = authors.ContainsKey(fid) ? authors[fid].Item1 : "";
                        if (!string.IsNullOrWhiteSpace(who) && !string.IsNullOrWhiteSpace(t)) summary = who + ": " + t;
                        else if (!string.IsNullOrWhiteSpace(t)) summary = t;
                        else if (!string.IsNullOrWhiteSpace(who)) summary = who + " (" + summary + ")";
                    }
                    list.Add(new VkNotification { Type = type, DateUnix = date, Summary = summary });
                }
            }
            return new Tuple<List<VkNotification>, string>(list, nextFrom);
        }

        public async Task<List<VkNotification>> GetNotificationsAsync(int count)
        {
            Tuple<List<VkNotification>, string> res = await GetNotificationsPagedAsync("", count);
            return res.Item1;
        }

        public async Task<List<VkPost>> SearchPostsAsync(string query, int count)
        {
            IJsonValue val = await CallAsync("newsfeed.search", new Dictionary<string, string>
            {
                { "q", query },
                { "extended", "1" },
                { "count", count.ToString() }
            });
            JsonObject obj = val.GetObject();
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkPost> posts = new List<VkPost>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) posts.Add(ParsePost(iv.GetObject(), authors));
                }
            }
            return posts;
        }

        public async Task<List<VkUser>> SearchUsersAsync(string query, int count, int offset = 0)
        {
            IJsonValue val = await CallAsync("users.search", new Dictionary<string, string>
            {
                { "q", query },
                { "fields", "photo_100,online,status,city,bdate" },
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            });
            return ParseUsersFromResponse(val);
        }

        public async Task<List<VkGroup>> SearchGroupsAsync(string query, int count, int offset = 0)
        {
            IJsonValue val = await CallAsync("groups.search", new Dictionary<string, string>
            {
                { "q", query },
                { "count", count.ToString() },
                { "offset", offset.ToString() }
            });
            List<VkGroup> list = new List<VkGroup>();
            if (val.ValueType != JsonValueType.Object) return list;
            JsonObject obj = val.GetObject();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject o = iv.GetObject();
                    list.Add(new VkGroup
                    {
                        Id = GetLong(o, "id"),
                        Name = GetStr(o, "name"),
                        ScreenName = GetStr(o, "screen_name"),
                        PhotoUrl = GetStr(o, "photo_100"),
                        MembersCount = GetInt(o, "members_count"),
                        IsMember = GetInt(o, "is_member") == 1
                    });
                }
            }
            return list;
        }

        public async Task<Tuple<List<VkPost>, string>> SearchPostsPagedAsync(string query, string startFrom, int count)
        {
            Dictionary<string, string> args = new Dictionary<string, string>
            {
                { "q", query },
                { "extended", "1" },
                { "count", count.ToString() }
            };
            if (!string.IsNullOrWhiteSpace(startFrom)) args["start_from"] = startFrom;
            IJsonValue val = await CallAsync("newsfeed.search", args);
            JsonObject obj = val.GetObject();
            Dictionary<long, Tuple<string, string>> authors = BuildAuthorMap(obj);
            List<VkPost> posts = new List<VkPost>();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) posts.Add(ParsePost(iv.GetObject(), authors));
                }
            }
            return Tuple.Create(posts, GetStr(obj, "next_from"));
        }

        public async Task<byte[]> DownloadBytesAsync(string url)
        {
            return await _http.GetByteArrayAsync(url);
        }

        private List<VkUser> ParseUsersFromResponse(IJsonValue val)
        {
            List<VkUser> list = new List<VkUser>();
            if (val.ValueType != JsonValueType.Object) return list;
            JsonObject obj = val.GetObject();
            if (obj.ContainsKey("items") && obj["items"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["items"].GetArray())
                {
                    if (iv.ValueType == JsonValueType.Object) list.Add(ParseUser(iv.GetObject()));
                }
            }
            return list;
        }

        private VkUser ParseUser(JsonObject o)
        {
            string city = o.ContainsKey("city") && o["city"].ValueType == JsonValueType.Object ? GetStr(o["city"].GetObject(), "title") : "";
            return new VkUser
            {
                Id = GetLong(o, "id"),
                Name = (GetStr(o, "first_name") + " " + GetStr(o, "last_name")).Trim(),
                PhotoUrl = GetStr(o, "photo_100"),
                IsOnline = GetInt(o, "online") == 1,
                Status = GetStr(o, "status"),
                City = city,
                BDate = GetStr(o, "bdate")
            };
        }

        private Dictionary<long, Tuple<string, string>> BuildAuthorMap(JsonObject obj)
        {
            Dictionary<long, Tuple<string, string>> map = new Dictionary<long, Tuple<string, string>>();
            if (obj.ContainsKey("profiles") && obj["profiles"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["profiles"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject p = iv.GetObject();
                    long id = GetLong(p, "id");
                    map[id] = Tuple.Create((GetStr(p, "first_name") + " " + GetStr(p, "last_name")).Trim(), GetStr(p, "photo_100"));
                }
            }
            if (obj.ContainsKey("groups") && obj["groups"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["groups"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject g = iv.GetObject();
                    long id = -GetLong(g, "id");
                    map[id] = Tuple.Create(GetStr(g, "name"), GetStr(g, "photo_100"));
                }
            }
            return map;
        }

        private Dictionary<long, bool> BuildOnlineMap(JsonObject obj)
        {
            Dictionary<long, bool> map = new Dictionary<long, bool>();
            if (obj.ContainsKey("profiles") && obj["profiles"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in obj["profiles"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject p = iv.GetObject();
                    map[GetLong(p, "id")] = GetInt(p, "online") == 1;
                }
            }
            return map;
        }

        private VkPost ParsePost(JsonObject o, Dictionary<long, Tuple<string, string>> authors)
        {
            long ownerId = o.ContainsKey("source_id") ? GetLong(o, "source_id") : GetLong(o, "owner_id");
            long postId = o.ContainsKey("post_id") ? GetLong(o, "post_id") : GetLong(o, "id");
            VkPost p = new VkPost
            {
                OwnerId = ownerId,
                PostId = postId,
                DateUnix = GetLong(o, "date"),
                Text = GetStr(o, "text")
            };
            if (authors.ContainsKey(ownerId))
            {
                p.AuthorName = authors[ownerId].Item1;
                p.AuthorPhoto = authors[ownerId].Item2;
            }
            else p.AuthorName = "VK #" + ownerId;

            if (o.ContainsKey("likes") && o["likes"].ValueType == JsonValueType.Object)
            {
                JsonObject lk = o["likes"].GetObject();
                p.LikesCount = GetInt(lk, "count");
                p.UserLiked = GetInt(lk, "user_likes") == 1;
            }
            if (o.ContainsKey("comments") && o["comments"].ValueType == JsonValueType.Object)
                p.CommentsCount = GetInt(o["comments"].GetObject(), "count");
            if (o.ContainsKey("reposts") && o["reposts"].ValueType == JsonValueType.Object)
                p.RepostsCount = GetInt(o["reposts"].GetObject(), "count");
            if (o.ContainsKey("views") && o["views"].ValueType == JsonValueType.Object)
                p.ViewsCount = GetInt(o["views"].GetObject(), "count");
            p.MarkedAsAds = GetInt(o, "marked_as_ads") == 1;

            if (o.ContainsKey("copy_history") && o["copy_history"].ValueType == JsonValueType.Array && o["copy_history"].GetArray().Count > 0)
            {
                IJsonValue chv = o["copy_history"].GetArray()[0];
                if (chv.ValueType == JsonValueType.Object)
                {
                    JsonObject ch = chv.GetObject();
                    long chOwner = GetLong(ch, "owner_id");
                    p.RepostOwnerId = chOwner;
                    p.RepostAuthorName = authors.ContainsKey(chOwner) ? authors[chOwner].Item1 : ("VK #" + chOwner);
                    p.RepostText = GetStr(ch, "text");
                    if (ch.ContainsKey("attachments") && ch["attachments"].ValueType == JsonValueType.Array)
                    {
                        foreach (IJsonValue chAttVal in ch["attachments"].GetArray())
                        {
                            if (chAttVal.ValueType != JsonValueType.Object) continue;
                            JsonObject chAtt = chAttVal.GetObject();
                            string chType = GetStr(chAtt, "type");
                            if (chType == "photo" && string.IsNullOrWhiteSpace(p.RepostPhotoUrl) && chAtt.ContainsKey("photo") && chAtt["photo"].ValueType == JsonValueType.Object)
                            {
                                string pu = ExtractPhotoUrls(chAtt["photo"].GetObject()).Item2;
                                if (!string.IsNullOrWhiteSpace(pu)) p.RepostPhotoUrl = pu;
                            }
                            else if (chType == "video" && string.IsNullOrWhiteSpace(p.VideoTitle) && chAtt.ContainsKey("video") && chAtt["video"].ValueType == JsonValueType.Object)
                            {
                                JsonObject vo = chAtt["video"].GetObject();
                                p.VideoTitle = GetStr(vo, "title");
                                p.VideoOwnerId = GetLong(vo, "owner_id");
                                p.VideoId = GetLong(vo, "id");
                                p.VideoAccessKey = GetStr(vo, "access_key");
                                p.VideoPlayerUrl = "https://vk.com/video" + p.VideoOwnerId + "_" + p.VideoId;
                            }
                            else if (chType == "audio" && string.IsNullOrWhiteSpace(p.AudioTitle) && chAtt.ContainsKey("audio") && chAtt["audio"].ValueType == JsonValueType.Object)
                            {
                                JsonObject ao = chAtt["audio"].GetObject();
                                string artist = GetStr(ao, "artist");
                                string title = GetStr(ao, "title");
                                p.AudioTitle = (artist + " - " + title).Trim(' ', '-');
                                p.AudioUrl = GetStr(ao, "url");
                                p.AudioOwnerId = GetLong(ao, "owner_id");
                                p.AudioId = GetLong(ao, "id");
                                p.AudioAccessKey = GetStr(ao, "access_key");
                            }
                        }
                    }
                }
            }

            if (o.ContainsKey("attachments") && o["attachments"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in o["attachments"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject att = iv.GetObject();
                    string type = GetStr(att, "type");
                    if (type == "photo" && att.ContainsKey("photo") && att["photo"].ValueType == JsonValueType.Object)
                    {
                        Tuple<string, string> u = ExtractPhotoUrls(att["photo"].GetObject());
                        if (!string.IsNullOrWhiteSpace(u.Item2)) p.PhotoUrls.Add(u.Item2);
                    }
                    else if (type == "video" && att.ContainsKey("video") && att["video"].ValueType == JsonValueType.Object)
                    {
                        JsonObject vo = att["video"].GetObject();
                        p.VideoTitle = GetStr(vo, "title");
                        p.VideoOwnerId = GetLong(vo, "owner_id");
                        p.VideoId = GetLong(vo, "id");
                        p.VideoAccessKey = GetStr(vo, "access_key");
                        p.VideoPlayerUrl = "https://vk.com/video" + p.VideoOwnerId + "_" + p.VideoId;
                    }
                    else if (type == "audio" && att.ContainsKey("audio") && att["audio"].ValueType == JsonValueType.Object)
                    {
                        JsonObject ao = att["audio"].GetObject();
                        string artist = GetStr(ao, "artist");
                        string title = GetStr(ao, "title");
                        p.AudioTitle = (artist + " - " + title).Trim(' ', '-');
                        p.AudioUrl = GetStr(ao, "url");
                        p.AudioOwnerId = GetLong(ao, "owner_id");
                        p.AudioId = GetLong(ao, "id");
                        p.AudioAccessKey = GetStr(ao, "access_key");
                    }
                    else if (type == "poll" && att.ContainsKey("poll") && att["poll"].ValueType == JsonValueType.Object)
                    {
                        JsonObject po = att["poll"].GetObject();
                        VkPoll poll = new VkPoll
                        {
                            OwnerId = GetLong(po, "owner_id"),
                            PollId = GetLong(po, "id"),
                            Question = GetStr(po, "question"),
                            Votes = GetInt(po, "votes"),
                            SelectedAnswerId = GetLong(po, "answer_id")
                        };
                        if (po.ContainsKey("answers") && po["answers"].ValueType == JsonValueType.Array)
                        {
                            foreach (IJsonValue av in po["answers"].GetArray())
                            {
                                if (av.ValueType != JsonValueType.Object) continue;
                                JsonObject ao = av.GetObject();
                                double rate = 0;
                                if (ao.ContainsKey("rate") && ao["rate"].ValueType == JsonValueType.Number) rate = ao["rate"].GetNumber();
                                poll.Answers.Add(new VkPollAnswer
                                {
                                    Id = GetLong(ao, "id"),
                                    Text = GetStr(ao, "text"),
                                    Votes = GetInt(ao, "votes"),
                                    Rate = rate
                                });
                            }
                        }
                        p.Poll = poll;
                    }
                }
            }
            return p;
        }

        private Tuple<string, string> ExtractPhotoUrls(JsonObject photo)
        {
            string thumb = "";
            string full = "";
            int bestW = -1;
            if (photo.ContainsKey("sizes") && photo["sizes"].ValueType == JsonValueType.Array)
            {
                foreach (IJsonValue iv in photo["sizes"].GetArray())
                {
                    if (iv.ValueType != JsonValueType.Object) continue;
                    JsonObject s = iv.GetObject();
                    int w = GetInt(s, "width");
                    string u = GetStr(s, "url");
                    if (string.IsNullOrWhiteSpace(u)) continue;
                    if (string.IsNullOrWhiteSpace(thumb) || (w >= 200 && w <= 420)) thumb = u;
                    if (w >= bestW) { bestW = w; full = u; }
                }
            }
            return Tuple.Create(string.IsNullOrWhiteSpace(thumb) ? full : thumb, full);
        }

        private static string GetStr(JsonObject o, string k)
        {
            if (o == null || !o.ContainsKey(k)) return "";
            IJsonValue v = o[k];
            if (v.ValueType == JsonValueType.String) return v.GetString();
            if (v.ValueType == JsonValueType.Number) return v.GetNumber().ToString();
            return "";
        }

        private static int GetInt(JsonObject o, string k)
        {
            if (o == null || !o.ContainsKey(k)) return 0;
            IJsonValue v = o[k];
            return v.ValueType == JsonValueType.Number ? (int)v.GetNumber() : 0;
        }

        private static long GetLong(JsonObject o, string k)
        {
            if (o == null || !o.ContainsKey(k)) return 0;
            IJsonValue v = o[k];
            return v.ValueType == JsonValueType.Number ? (long)v.GetNumber() : 0;
        }
    }
}
