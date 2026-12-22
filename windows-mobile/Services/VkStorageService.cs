using System;
using System.Threading.Tasks;
using VKMetroW10M.Models;
using Windows.Data.Json;
using Windows.Storage;

namespace VKMetroW10M.Services
{
    public class VkStorageService
    {
        private const string FileName = "vk_metro_settings_v2.json";
        public VkSettings Settings { get; private set; }

        public VkStorageService()
        {
            Settings = new VkSettings();
        }

        public async Task LoadAsync()
        {
            try
            {
                StorageFolder folder = ApplicationData.Current.LocalFolder;
                IStorageItem item = await folder.TryGetItemAsync(FileName);
                if (item == null) return;
                StorageFile file = item as StorageFile;
                if (file == null) return;
                string raw = await FileIO.ReadTextAsync(file);
                if (string.IsNullOrWhiteSpace(raw)) return;
                JsonObject jo = JsonObject.Parse(raw);
                Settings.AccessToken = GetStr(jo, "accessToken", string.Empty);
                Settings.CustomAppId = GetStr(jo, "customAppId", "4083558");
                Settings.UserId = GetStr(jo, "userId", string.Empty);
                Settings.UserName = GetStr(jo, "userName", string.Empty);
                Settings.UserStatus = GetStr(jo, "userStatus", string.Empty);
                Settings.PostDraft = GetStr(jo, "postDraft", string.Empty);
                Settings.LightTheme = GetStr(jo, "lightTheme", "0") == "1";
            }
            catch { }
        }

        public async Task SaveAsync()
        {
            try
            {
                JsonObject jo = new JsonObject();
                jo["accessToken"] = JsonValue.CreateStringValue(Settings.AccessToken ?? string.Empty);
                jo["customAppId"] = JsonValue.CreateStringValue(Settings.CustomAppId ?? "4083558");
                jo["userId"] = JsonValue.CreateStringValue(Settings.UserId ?? string.Empty);
                jo["userName"] = JsonValue.CreateStringValue(Settings.UserName ?? string.Empty);
                jo["userStatus"] = JsonValue.CreateStringValue(Settings.UserStatus ?? string.Empty);
                jo["postDraft"] = JsonValue.CreateStringValue(Settings.PostDraft ?? string.Empty);
                jo["lightTheme"] = JsonValue.CreateStringValue(Settings.LightTheme ? "1" : "0");

                StorageFolder folder = ApplicationData.Current.LocalFolder;
                StorageFile tmp = await folder.CreateFileAsync(FileName + ".tmp", CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteTextAsync(tmp, jo.Stringify());
                await tmp.RenameAsync(FileName, NameCollisionOption.ReplaceExisting);
            }
            catch { }
        }

        private static string GetStr(JsonObject jo, string key, string defVal)
        {
            if (jo == null || !jo.ContainsKey(key)) return defVal;
            IJsonValue v = jo[key];
            return v.ValueType == JsonValueType.String ? v.GetString() : defVal;
        }
    }
}
