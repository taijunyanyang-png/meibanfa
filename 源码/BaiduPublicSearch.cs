using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RestaurantReviews
{
    internal sealed class BaiduPublicSearch : IDisposable
    {
        private static readonly Regex PlaceData = new Regex(@"var dataAll = (\{[^\r\n]+\});",
            RegexOptions.Compiled, TimeSpan.FromSeconds(1));
        private static readonly Regex PlaceListData = new Regex(@"mixlist\.js""\)\.createWidget\((\{[^\r\n]+?\})\);",
            RegexOptions.Compiled, TimeSpan.FromSeconds(1));
        private static readonly Regex PlaceUid = new Regex("^[0-9a-fA-F]{16,32}$", RegexOptions.Compiled);
        private readonly HttpClient client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, SslProtocols = SslProtocols.Tls12,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 5000000 };

        public async Task<NearbyPlace> ReadPlaceDetailAsync(string id, MapCenter center, CancellationToken token)
        {
            if (!PlaceUid.IsMatch(id)) return null;
            string link = DetailUrl(id);
            try
            {
                using (var response = await client.GetAsync(link, token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) return null;
                    return ReadDetail(await response.Content.ReadAsStringAsync().ConfigureAwait(false), id, center, link);
                }
            }
            catch (HttpRequestException) { return null; }
            catch (TaskCanceledException) { token.ThrowIfCancellationRequested(); return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        public async Task<List<NearbyPlace>> SearchCityAsync(string keyword, MapCenter center, CancellationToken token)
        {
            try
            {
                using (var response = await client.GetAsync(CitySearchUrl(keyword), token).ConfigureAwait(false))
                {
                    if (response.IsSuccessStatusCode)
                        return ReadList(await response.Content.ReadAsStringAsync().ConfigureAwait(false), center);
                }
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { token.ThrowIfCancellationRequested(); }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (RegexMatchTimeoutException) { }
            return new List<NearbyPlace>();
        }

        internal static string CitySearchUrl(string keyword)
        {
            return SearchUrl(keyword, "");
        }

        internal static string CampusSearchUrl(string keyword)
        {
            return SearchUrl(keyword, "&c=179&nb_x=13374946.38&nb_y=3519353.28&center_rank=1") +
                Uri.EscapeDataString("center_name=浙江工商大学东门") + "/";
        }

        private static string SearchUrl(string keyword, string parameters)
        {
            string query = "qt=s&wd=" + keyword.Replace('&', ' ').Replace('=', ' ') + parameters;
            return "https://map.baidu.com/mobile/webapp/place/list/" + Uri.EscapeDataString(query) + "/";
        }

        private static string DetailUrl(string id)
        {
            return "https://map.baidu.com/mobile/webapp/place/detail/qt%3Dninf%26uid%3D" + id + "/";
        }

        private static List<NearbyPlace> ReadList(string html, MapCenter center)
        {
            var places = new List<NearbyPlace>();
            Match data = PlaceListData.Match(html);
            if (!data.Success) return places;
            var serializer = new JavaScriptSerializer { MaxJsonLength = 5000000 };
            var page = serializer.Deserialize<Dictionary<string, object>>(data.Groups[1].Value);
            object content;
            if (page == null || !page.TryGetValue("content", out content) || !(content is System.Collections.IEnumerable)) return places;
            foreach (var item in ((System.Collections.IEnumerable)content).OfType<Dictionary<string, object>>())
            {
                string id = Read(item, "uid");
                string name = Read(item, "name");
                string address = Read(item, "addr");
                string tag = Read(item, "std_tag");
                if (Read(item, "status") != "1" || !PlaceUid.IsMatch(id) || name.Length == 0 || address.Length == 0 || !IsFood(tag)) continue;
                places.Add(CreatePlace(id, name, address, Read(item, "city_name"), tag,
                    Object(Object(item, "ext"), "detail_info"), (Numeric(item, "x") ?? 0) / 100, (Numeric(item, "y") ?? 0) / 100,
                    center, DetailUrl(id)));
            }
            return places;
        }

        internal static NearbyPlace ReadDetail(string html, string id, MapCenter center, string link)
        {
            Match match = PlaceData.Match(html);
            if (!match.Success) return null;
            var serializer = new JavaScriptSerializer { MaxJsonLength = 5000000 };
            var page = serializer.Deserialize<Dictionary<string, object>>(match.Groups[1].Value);
            var facts = Object(page, "base");
            var item = Object(Object(page, "infData"), "content");
            string name = Read(facts, "name");
            string address = Read(facts, "addr");
            string tag = Read(facts, "std_tag");
            if (!string.Equals(Read(facts, "uid"), id, StringComparison.OrdinalIgnoreCase) || !IsFood(tag) ||
                name.Length == 0 || address.Length == 0) return null;
            return CreatePlace(id, name, address, Read(item, "city_name"), tag,
                Object(Object(item, "ext"), "detail_info"), Numeric(facts, "locX") ?? 0, Numeric(facts, "locY") ?? 0, center, link);
        }

        private static bool IsFood(string tag)
        {
            return tag == "美食" || tag.StartsWith("美食;", StringComparison.Ordinal);
        }

        private static NearbyPlace CreatePlace(string id, string name, string address, string city, string tag,
            Dictionary<string, object> detail, double x, double y, MapCenter center, string link)
        {
            int? distance = null;
            // This inverse projection is valid from 30 to 45 degrees north.
            if (Math.Abs(x) > 0 && Math.Abs(x) <= 20037726 && y >= 3481989.83 && y < 5591021)
            {
                double z = y / 4482777.06;
                double latitude = 0.03278182852591 + z * (40.31678527705744 + z * (0.65659298677277 + z *
                    (-4.44255534477492 + z * (0.85341911805263 + z * (0.12923347998204 - z * 0.04625736007561)))));
                double longitude = x * 0.000008983055099779535 - 0.00000001981981304930552;
                distance = (int)Math.Round(center.DistanceTo(latitude, longitude));
            }
            double? rating = Numeric(detail, "overall_rating");
            if (!(rating > 0 && rating <= 5)) rating = null;
            string cuisine = Read(detail, "tag");
            if (cuisine == "美食" || cuisine == "其他") cuisine = "";
            return new NearbyPlace
            {
                Id = id, Name = name, Address = address, City = city, Rating = rating, Cuisine = cuisine,
                AverageSpend = NearbyPlace.ParseSpend(Read(detail, "price")), SourceUrl = link,
                Distance = distance, Category = FoodCategory.Classify(name, "", tag + " " + cuisine, FoodCategory.Other)
            };
        }

        private static Dictionary<string, object> Object(Dictionary<string, object> fields, string key)
        {
            object value;
            return fields != null && fields.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }

        private static string Read(Dictionary<string, object> fields, string key)
        {
            object value;
            return fields != null && fields.TryGetValue(key, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";
        }

        private static double? Numeric(Dictionary<string, object> fields, string key)
        {
            double value;
            return double.TryParse(Read(fields, key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value) ? (double?)value : null;
        }

        public void Dispose() { client.Dispose(); }
    }
}
