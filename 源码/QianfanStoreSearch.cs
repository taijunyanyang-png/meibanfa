using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RestaurantReviews
{
    internal sealed class StoreSearchReference
    {
        public Uri Url;
        public string Title;
        public string Snippet;
        public string BaiduUid;
    }

    internal sealed class QianfanStoreSearch : IDisposable
    {
        private const string Endpoint = "https://qianfan.baidubce.com/v2/ai_search/web_search";
        private readonly HttpClient client;
        private static readonly Regex Tags = new Regex("<[^>]*>", RegexOptions.Compiled);
        private static readonly Regex BaiduPlaceUid = new Regex(@"(?:[?&/]|^)uid=([0-9a-f]{16,32})(?=[&#/]|$)", RegexOptions.IgnoreCase);
        private static readonly Regex StreetNumber = new Regex(@"([\p{IsCJKUnifiedIdeographs}]{1,12}(?:大道|大街|路|街|巷|弄)\s*\d+(?:[-－]\d+)?\s*号)", RegexOptions.Compiled);
        private static readonly Regex AddressPrefix = new Regex(@"^(?:浙江省)?(?:杭州市?)?(?:西湖区|拱墅区|上城区|滨江区|萧山区|余杭区|临平区|钱塘区|富阳区|临安区)?", RegexOptions.Compiled);
        private static readonly Regex PlaceAddress = new Regex(@"(?:门店地址\s*[:：]?|地址\s*[:：]|地址为)\s*([^，,。；;|]{3,94}?)(?=\s*(?:电话号码|联系电话|电话|营业时间|类型\s*[:：]|地理坐标|人均|评分|点评|\||[，,。；;]|$))", RegexOptions.Compiled);
        private static readonly Regex AverageSpend = new Regex(@"(?:人\s*均(?:消费|价格)?\s*[:：]?\s*[¥￥]?\s*(\d{1,5}(?:\.\d{1,2})?)|[¥￥]\s*(\d{1,5}(?:\.\d{1,2})?)\s*(?:元)?\s*/\s*人)", RegexOptions.Compiled);
        private static readonly Regex MapRating = new Regex(@"(?:综合评分|评分)\s*[:：]?\s*([0-5](?:\.\d{1,2})?)(?![\d.])", RegexOptions.Compiled);

        public QianfanStoreSearch() : this(new HttpClientHandler { AllowAutoRedirect = false }) { }

        internal QianfanStoreSearch(HttpMessageHandler handler)
        {
            client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 4000000 };
        }

        public async Task<List<StoreSearchReference>> SearchAsync(string query, string key, CancellationToken token)
        {
            var body = new
            {
                messages = new[] { new { role = "user", content = LimitQuery(query) } },
                search_source = "baidu_search_v2", edition = "standard",
                resource_type_filter = new[] { new { type = "web", top_k = 25 } }
            };
            var serializer = new JavaScriptSerializer { MaxJsonLength = 4000000 };
            using (var request = new HttpRequestMessage(HttpMethod.Post, Endpoint))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                request.Content = new StringContent(serializer.Serialize(body), Encoding.UTF8, "application/json");
                using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    int status = (int)response.StatusCode;
                    if (status == 401 || status == 403)
                        throw new InvalidOperationException("千帆拒绝了访问，请在「联网设置」检查千帆 Key 和百度搜索权限。");
                    if (status == 429) throw new InvalidOperationException("千帆搜索达到频率或额度限制，可稍后再试。");
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException("千帆搜索暂未响应（HTTP " + status + "）。");
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var fields = serializer.Deserialize<Dictionary<string, object>>(json);
                    string code = Value(fields, "code");
                    if (fields == null || (code.Length > 0 && code != "0" && code != "200"))
                        throw new InvalidOperationException("千帆未完成搜索，请检查 Key、搜索权限或可用额度。");
                    object raw;
                    var results = new List<StoreSearchReference>();
                    if (!fields.TryGetValue("references", out raw) || !(raw is System.Collections.IEnumerable)) return results;
                    foreach (var item in ((System.Collections.IEnumerable)raw).OfType<Dictionary<string, object>>())
                    {
                        Uri url;
                        if (!Uri.TryCreate(Value(item, "url"), UriKind.Absolute, out url) ||
                            (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp)) continue;
                        string snippet = Value(item, "snippet");
                        results.Add(new StoreSearchReference
                        {
                            Url = url, Title = PlainText(Value(item, "title")),
                            Snippet = PlainText(snippet.Length > 0 ? snippet : Value(item, "content")),
                            BaiduUid = ReadBaiduUid(url)
                        });
                    }
                    return results.GroupBy(item => item.Url.AbsoluteUri, StringComparer.Ordinal).Select(group => group.First()).ToList();
                }
            }
        }

        internal static bool Confirms(NearbyPlace place, StoreSearchReference reference, Func<string, string> normalize)
        {
            if (!string.IsNullOrEmpty(reference.BaiduUid)) return string.Equals(place.Id, reference.BaiduUid, StringComparison.OrdinalIgnoreCase);
            string title = normalize(reference.Title);
            string snippet = normalize(reference.Snippet);
            string name = normalize(place.Name);
            string brand = normalize(place.Name.Split('(', '（', '·')[0]);
            string city = normalize((place.City ?? "").TrimEnd('市'));
            if (city.Length < 2 || (!title.Contains(city) && !snippet.Contains(city))) return false;
            string streetAddress = AddressPrefix.Replace(place.Address ?? "", "");
            int subdistrict = streetAddress.IndexOf("街道", StringComparison.Ordinal);
            if (subdistrict >= 0) streetAddress = streetAddress.Substring(subdistrict + 2).TrimStart();
            string door = normalize(StreetNumber.Match(streetAddress).Value);
            bool sameAddress = door.Length > 0 && (title.Contains(door) || snippet.Contains(door));
            if (brand.Length >= 2 && sameAddress && (title.Contains(brand) || snippet.Contains(brand))) return true;
            bool exactBranch = title.Contains(name) || (brand.Length < name.Length && snippet.Contains(name));
            return name.Length >= 4 && exactBranch;
        }

        internal static NearbyPlace ReadPlaceSnippet(StoreSearchReference reference)
        {
            string host = reference.Url.Host.ToLowerInvariant();
            string path = reference.Url.AbsolutePath;
            bool isMap = !string.IsNullOrEmpty(reference.BaiduUid) ||
                ((host == "www.amap.com" || host == "ditu.amap.com") && Regex.IsMatch(path, @"^/place/[A-Za-z0-9]+/?$"));
            bool isDianping = (host == "www.dianping.com" || host == "m.dianping.com") && Regex.IsMatch(path, @"^/shop/[A-Za-z0-9]+/?$");
            bool isTravel = (host == "you.ctrip.com" && Regex.IsMatch(path, @"^/food/[^/]+/[^/]+\.html$")) ||
                (host == "gs.ctrip.com" && path.StartsWith("/html5/you/foods/fooddetail/", StringComparison.Ordinal)) ||
                ((host == "www.trip.com" || host == "hk.trip.com" || host == "tw.trip.com" || host == "us.trip.com") &&
                 Regex.IsMatch(path, @"^/restaurant/[^/]+/[^/]+/detail/[^/]+/?$"));
            if (!isMap && !isDianping && !isTravel) return null;

            if (isMap && string.IsNullOrEmpty(reference.BaiduUid) &&
                !Regex.IsMatch(reference.Title + " " + reference.Snippet, @"餐厅|餐饮|美食|料理|火锅|烧烤|咖啡|奶茶|米线|小吃|饭店")) return null;
            Match bracketed = Regex.Match(reference.Title, @"^[〖【]([^〗】]+)[〗】]");
            string name = bracketed.Success ? bracketed.Groups[1].Value :
                Regex.Split(reference.Title, @"\s+-\s+|\s+\([A-Za-z]|攻略[,，]|美食介绍[,，]|\|")[0].Trim();
            if (isTravel && name.StartsWith("杭州", StringComparison.Ordinal) && name.Length > 4) name = name.Substring(2).Trim();
            if (name.Length < 2 || name.Length > 66 || Regex.IsMatch(name, @"^(?:上传图片|大众点评|携程美食|用户评价|全部点评)$")) return null;
            string address = PlaceAddress.Match(reference.Snippet).Groups[1].Value.Trim();
            if (address.Length == 0) address = StreetNumber.Match(reference.Snippet).Value;
            string tag = Regex.Match(reference.Title, @"餐饮服务[;；]([^|]+)").Groups[1].Value.Trim();
            Match spend = AverageSpend.Match(reference.Snippet);
            double rating;
            return new NearbyPlace
            {
                Id = string.IsNullOrEmpty(reference.BaiduUid) ? reference.Url.GetLeftPart(UriPartial.Path).TrimEnd('/') : reference.BaiduUid,
                Name = name, Address = address.Length == 0 ? "暂无地址" : address, City = "",
                Category = FoodCategory.Classify(name, "", tag, FoodCategory.Other),
                Rating = isMap && double.TryParse(MapRating.Match(reference.Snippet).Groups[1].Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out rating) && rating > 0 && rating <= 5 ? (double?)rating : null,
                AverageSpend = NearbyPlace.ParseSpend(spend.Groups[1].Success ? spend.Groups[1].Value : spend.Groups[2].Value),
                SourceUrl = reference.Url.AbsoluteUri
            };
        }

        private static string ReadBaiduUid(Uri url)
        {
            if (!url.Host.Equals("map.baidu.com", StringComparison.OrdinalIgnoreCase) &&
                !url.Host.Equals("api.map.baidu.com", StringComparison.OrdinalIgnoreCase)) return "";
            if (!url.AbsolutePath.Contains("/place/detail") && !url.AbsolutePath.StartsWith("/poi/", StringComparison.Ordinal)) return "";
            return BaiduPlaceUid.Match(Uri.UnescapeDataString(url.AbsolutePath + url.Query)).Groups[1].Value;
        }

        private static string PlainText(string value)
        {
            return WebUtility.HtmlDecode(Tags.Replace(value, " ")).Trim();
        }

        private static string LimitQuery(string query)
        {
            var value = new StringBuilder();
            int width = 0;
            foreach (char ch in query)
            {
                width += ch > 127 ? 2 : 1;
                if (width > 72) break;
                value.Append(ch);
            }
            return value.ToString();
        }

        private static string Value(Dictionary<string, object> fields, string key)
        {
            object value;
            return fields != null && fields.TryGetValue(key, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";
        }

        public void Dispose() { client.Dispose(); }
    }
}
