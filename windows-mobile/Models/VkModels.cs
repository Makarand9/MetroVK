using System;
using System.Collections.Generic;

namespace VKMetroW10M.Models
{
    public class VkSettings
    {
        public string AccessToken { get; set; } = "";
        public string UserId { get; set; } = "";
        public string UserName { get; set; } = "";
        public string UserStatus { get; set; } = "";
        public string CustomAppId { get; set; } = "4083558";
        public string PostDraft { get; set; } = "";
        public bool LightTheme { get; set; } = false;
        public bool InvisibleMode { get; set; } = false;
        public bool BlockAds { get; set; } = true;
        public string MutedKeywords { get; set; } = "";
        public string PinCode { get; set; } = "";
        public List<VkSavedAccount> SavedAccounts { get; set; } = new List<VkSavedAccount>();
    }

    public class VkUser
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string PhotoUrl { get; set; } = "";
        public bool IsOnline { get; set; }
        public string Status { get; set; } = "";
        public string City { get; set; } = "";
        public string BDate { get; set; } = "";
    }

    public class VkPost
    {
        public long OwnerId { get; set; }
        public long PostId { get; set; }
        public string AuthorName { get; set; } = "";
        public string AuthorPhoto { get; set; } = "";
        public long DateUnix { get; set; }
        public string Text { get; set; } = "";
        public List<string> PhotoUrls { get; set; } = new List<string>();
        public string VideoTitle { get; set; } = "";
        public string VideoPlayerUrl { get; set; } = "";
        public long VideoOwnerId { get; set; }
        public long VideoId { get; set; }
        public string VideoAccessKey { get; set; } = "";
        public string AudioTitle { get; set; } = "";
        public string AudioUrl { get; set; } = "";
        public long AudioOwnerId { get; set; }
        public long AudioId { get; set; }
        public string AudioAccessKey { get; set; } = "";
        public int LikesCount { get; set; }
        public bool UserLiked { get; set; }
        public int CommentsCount { get; set; }
        public int RepostsCount { get; set; }
        public int ViewsCount { get; set; }
        public bool MarkedAsAds { get; set; }
        public long RepostOwnerId { get; set; }
        public string RepostAuthorName { get; set; } = "";
        public string RepostText { get; set; } = "";
        public string RepostPhotoUrl { get; set; } = "";
        public VkPoll Poll { get; set; }
    }

    public class VkComment
    {
        public long Id { get; set; }
        public long FromId { get; set; }
        public string AuthorName { get; set; } = "";
        public long DateUnix { get; set; }
        public string Text { get; set; } = "";
    }

    public class VkConversation
    {
        public long PeerId { get; set; }
        public string Title { get; set; } = "";
        public string PhotoUrl { get; set; } = "";
        public string LastText { get; set; } = "";
        public long LastDateUnix { get; set; }
        public int UnreadCount { get; set; }
        public bool IsOnline { get; set; }
    }

    public class VkMessage
    {
        public long Id { get; set; }
        public long FromId { get; set; }
        public string SenderName { get; set; } = "";
        public bool IsOutgoing { get; set; }
        public string Text { get; set; } = "";
        public string AttachmentSummary { get; set; } = "";
        public long DateUnix { get; set; }
    }

    public class VkVideo
    {
        public long OwnerId { get; set; }
        public long VideoId { get; set; }
        public string AccessKey { get; set; } = "";
        public string Title { get; set; } = "";
        public string ThumbUrl { get; set; } = "";
        public string PlayerUrl { get; set; } = "";
        public string DirectMp4Url { get; set; } = "";
        public Dictionary<string, string> StreamUrls { get; set; } = new Dictionary<string, string>();
        public int DurationSec { get; set; }
        public int Views { get; set; }
    }

    public class VkAudio
    {
        public long OwnerId { get; set; }
        public long AudioId { get; set; }
        public string AccessKey { get; set; } = "";
        public string Artist { get; set; } = "";
        public string Title { get; set; } = "";
        public int DurationSec { get; set; }
        public string Url { get; set; } = "";
    }

    public class VkPhoto
    {
        public long OwnerId { get; set; }
        public long PhotoId { get; set; }
        public string ThumbUrl { get; set; } = "";
        public string FullUrl { get; set; } = "";
        public string Caption { get; set; } = "";
        public long DateUnix { get; set; }
    }

    public class VkAlbum
    {
        public long Id { get; set; }
        public string Title { get; set; } = "";
        public int Size { get; set; }
        public string ThumbUrl { get; set; } = "";
    }

    public class VkGroup
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string ScreenName { get; set; } = "";
        public string PhotoUrl { get; set; } = "";
        public int MembersCount { get; set; }
        public bool IsMember { get; set; }
    }

    public class VkDoc
    {
        public long Id { get; set; }
        public long OwnerId { get; set; }
        public string Title { get; set; } = "";
        public string Ext { get; set; } = "";
        public long SizeBytes { get; set; }
        public string Url { get; set; } = "";
        public long DateUnix { get; set; }
    }

    public class VkNotification
    {
        public string Type { get; set; } = "";
        public long DateUnix { get; set; }
        public string Summary { get; set; } = "";
    }

    public class VkSavedAccount
    {
        public string UserId { get; set; } = "";
        public string UserName { get; set; } = "";
        public string AccessToken { get; set; } = "";
        public string AppId { get; set; } = "4083558";
    }

    public class VkPoll
    {
        public long OwnerId { get; set; }
        public long PollId { get; set; }
        public string Question { get; set; } = "";
        public int Votes { get; set; }
        public long SelectedAnswerId { get; set; }
        public List<VkPollAnswer> Answers { get; set; } = new List<VkPollAnswer>();
    }

    public class VkPollAnswer
    {
        public long Id { get; set; }
        public string Text { get; set; } = "";
        public int Votes { get; set; }
        public double Rate { get; set; }
    }

    public class VkDirectAuthResult
    {
        public string AccessToken { get; set; } = "";
        public string UserId { get; set; } = "";
        public bool Need2Fa { get; set; }
        public string ValidationSid { get; set; } = "";
        public string ValidationType { get; set; } = "";
        public string RedirectUri { get; set; } = "";
        public bool NeedCaptcha { get; set; }
        public string CaptchaSid { get; set; } = "";
        public string CaptchaImg { get; set; } = "";
        public string ErrorMessage { get; set; } = "";
    }
}
