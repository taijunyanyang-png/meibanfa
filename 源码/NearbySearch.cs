using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RestaurantReviews
{
    internal sealed class FoodCategory
    {
        public static readonly FoodCategory Other = new FoodCategory("其他餐饮", "餐饮", "");
        public readonly string Name;
        public readonly string Query;
        public readonly string[] Keywords;

        public static readonly FoodCategory[] All =
        {
            new FoodCategory("奶茶咖啡", "奶茶$咖啡$茶饮", "奶茶|咖啡|茶饮|茶百道|喜茶|蜜雪冰城|霸王茶姬|古茗|星巴克|costa|manner|m stand|奈雪|一点点|库迪"),
            new FoodCategory("便当简餐", "便当$简餐$盖饭$盒饭$拌饭$轻食", "便当|简餐|盖饭|盒饭|拌饭|轻食|快餐|卤肉饭|鸡公煲|黄焖鸡|蒸菜|烧腊|米饭|老乡鸡|乡村基|大米先生|真功夫|沙拉|木桶饭"),
            new FoodCategory("汉堡披萨", "汉堡$披萨$炸鸡$比萨", "汉堡|披萨|比萨|炸鸡|肯德基|麦当劳|必胜客|达美乐|kfc|domino|pizza|burger|塔斯汀|华莱士|德克士|尊宝"),
            new FoodCategory("粥食点心", "粥店$点心$包子$馄饨$蒸饺$甜点$糕点", "粥|点心|包子|小笼|馄饨|云吞|烧卖|蒸饺|糕点|甜点|烘焙|甜品|煎包|早餐|油条|烤饼|面包"),
            new FoodCategory("米粉汤面", "米粉$米线$汤面$拉面$粉面$面馆$河粉$酸辣粉", "米粉|米线|汤面|拉面|粉面|面馆|河粉|酸辣粉|螺蛳粉|牛肉面|拌面|担担面|热干面|过桥|粉店|面条|牛肉粉|烩面|重庆小面"),
            new FoodCategory("火锅冒菜", "火锅$冒菜$麻辣烫", "火锅|冒菜|麻辣烫|涮肉|海底捞|串串香"),
            new FoodCategory("日本料理", "日本料理$寿司$居酒屋", "日本料理|日式|日料|寿司|居酒屋|烧鸟|燒鳥|割烹|omakase"),
            new FoodCategory("韩国料理", "韩国料理$韩式餐厅", "韩国料理|韩式|韩食|韩餐|部队锅|小釜山|韩宫宴"),
            new FoodCategory("杭帮江浙菜", "杭帮菜$江浙菜$衢州菜", "杭帮|杭州菜|杭味|江浙菜|浙菜|衢州菜|桐庐菜|外婆家|新白鹿|東大方|东大方"),
            new FoodCategory("烧烤烤肉", "烧烤$烤肉$烤串$烤鱼", "烧烤|烤肉|烤串|烤鱼|烤龙虾"),
            new FoodCategory("地方风味", "川菜$湘菜$粤菜$东北菜$云南菜$新疆菜", "川菜|湘菜|粤菜|东北菜|客家菜|湖南菜|土菜|云南菜|新疆菜|云贵菜|潮汕菜|闽菜|顺德菜"),
            new FoodCategory("西餐轻食", "西餐$牛排$轻食$意大利餐厅", "西餐|牛排|轻食|意大利餐厅|法餐|西班牙菜|wagas|kpro")
        };

        // Prefer specific food types to the broad quick-meal tag.
        private static readonly int[] Priority = { 6, 7, 2, 0, 5, 4, 3, 8, 10, 9, 11, 1 };

        private FoodCategory(string name, string query, string keywords)
        {
            Name = name;
            Query = query;
            Keywords = keywords.Split('|');
        }

        public static FoodCategory Classify(string name, string brand, string tag, FoodCategory searchedAs)
        {
            string identity = name.Split('(', '（')[0] + " " + brand;
            return Find(identity) ?? Find(tag) ?? searchedAs;
        }

        private static FoodCategory Find(string value)
        {
            return Priority.Select(index => All[index]).FirstOrDefault(category =>
                category.Keywords.Any(word => value.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0));
        }
    }

    internal sealed class MapCenter
    {
        public double Latitude;
        public double Longitude;
        public string Address;
        public string City;
        public bool Approximate;

        public string Coordinates
        {
            get { return string.Format(CultureInfo.InvariantCulture, "{0:0.000000},{1:0.000000}", Latitude, Longitude); }
        }

        public double DistanceTo(double latitude, double longitude)
        {
            double radians = Math.PI / 180;
            double latitudeTerm = Math.Sin((latitude - Latitude) * radians / 2);
            double longitudeTerm = Math.Sin((longitude - Longitude) * radians / 2);
            double a = latitudeTerm * latitudeTerm + Math.Cos(Latitude * radians) * Math.Cos(latitude * radians) * longitudeTerm * longitudeTerm;
            return 12742000 * Math.Asin(Math.Sqrt(Math.Min(1, a)));
        }
    }

    internal sealed class NearbyPlace
    {
        public string Id;
        public string Name;
        public string Address;
        public string City;
        public FoodCategory Category;
        public double? Rating;
        public decimal? AverageSpend;
        public string Cuisine;
        public int? Distance;
        public string SourceUrl;

        public string RatingText
        {
            get { return Rating.HasValue ? Rating.Value.ToString("0.0#", CultureInfo.InvariantCulture) : "暂无评分"; }
        }

        public string CuisineText
        {
            get { return string.IsNullOrWhiteSpace(Cuisine) ? Category.Name : Cuisine; }
        }

        public string SpendText
        {
            get { return AverageSpend.HasValue ? "¥" + AverageSpend.Value.ToString("0.##", CultureInfo.InvariantCulture) : "暂无人均价"; }
        }

        internal static decimal? ParseSpend(string value)
        {
            decimal amount;
            return decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount) && amount > 0
                ? (decimal?)amount : null;
        }

        public string DistanceText
        {
            get
            {
                if (!Distance.HasValue) return "距离待核实";
                return Distance < 1000 ? Distance + " m" : (Distance.Value / 1000d).ToString("0.0#", CultureInfo.InvariantCulture) + " km";
            }
        }

        public static List<NearbyPlace> ByRating(IEnumerable<NearbyPlace> places)
        {
            return places.OrderByDescending(place => place.Rating)
                .ThenBy(place => place.Distance ?? int.MaxValue).ThenBy(place => place.Name, StringComparer.CurrentCulture).ToList();
        }
    }

    internal sealed class NearbyResults
    {
        public readonly List<NearbyPlace> Places;
        public readonly bool ReachedLimit;

        public NearbyResults(List<NearbyPlace> places, bool reachedLimit)
        {
            Places = places;
            ReachedLimit = reachedLimit;
        }
    }

    internal sealed class BaiduMaps : IDisposable
    {
        private const string Endpoint = "https://api.map.baidu.com";
        private const int PageSize = 20;
        private const int MaximumPages = 15;
        private readonly HttpClient client;

        public BaiduMaps() : this(new HttpClientHandler { AllowAutoRedirect = false }) { }

        internal BaiduMaps(HttpMessageHandler handler)
        {
            client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        }

        public async Task<MapCenter> ResolveAddressAsync(string city, string address, string key, CancellationToken token)
        {
            var fields = await GetAsync("/geocoding/v3/", key, token, "address", address, "city", city).ConfigureAwait(false);
            var result = Object(fields, "result");
            var location = Object(result, "location");
            string level = Value(result, "level");
            if (level == "国家" || level == "省" || level == "城市" || level == "区县")
                throw new InvalidOperationException("地图只定位到城市或区县。请补充小区、地标或门牌号。");
            string formattedAddress = Value(result, "formatted_address");
            MapCenter point = ReadCenter(location);
            point.Address = formattedAddress.Length > 0 ? formattedAddress : address;
            point.City = city;
            double? comprehension = Number(result, "comprehension");
            point.Approximate = (comprehension.HasValue && comprehension.Value < 70) || level == "道路";
            return point;
        }

        public async Task<MapCenter> ResolveLocationAsync(double latitude, double longitude, string key, CancellationToken token)
        {
            string location = string.Format(CultureInfo.InvariantCulture, "{0:0.000000},{1:0.000000}", latitude, longitude);
            var fields = await GetAsync("/reverse_geocoding/v3/", key, token, "location", location, "coordtype", "wgs84ll").ConfigureAwait(false);
            var result = Object(fields, "result");
            MapCenter point = ReadCenter(Object(result, "location"));
            point.Address = Value(result, "formatted_address");
            point.City = Value(Object(result, "addressComponent"), "city");
            return point;
        }

        public async Task<NearbyResults> SearchAsync(MapCenter center, int radius, string key,
            IProgress<string> progress, CancellationToken token)
        {
            if (radius <= 0) throw new ArgumentOutOfRangeException("radius");
            var places = new Dictionary<string, NearbyPlace>(StringComparer.Ordinal);
            bool reachedLimit = false;
            bool firstRequest = true;
            foreach (FoodCategory category in FoodCategory.All)
            {
                if (progress != null) progress.Report("正在查询「" + category.Name + "」…");
                var discovered = new HashSet<string>(StringComparer.Ordinal);
                int fetched = 0;
                for (int page = 0; page < MaximumPages; page++)
                {
                    if (!firstRequest) await Task.Delay(350, token).ConfigureAwait(false);
                    firstRequest = false;
                    var fields = await GetAsync("/place/v3/around", key, token,
                        "query", category.Query, "location", center.Coordinates,
                        "radius", radius.ToString(CultureInfo.InvariantCulture), "radius_limit", "true", "coord_type", "3",
                        "scope", "2", "filter", "industry_type:cater|sort_name:overall_rating|sort_rule:0",
                        "page_size", PageSize.ToString(CultureInfo.InvariantCulture),
                        "page_num", page.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
                    var pagePlaces = Collection(fields, "results");
                    if (pagePlaces.Length == 0) break;
                    int previousCount = discovered.Count;
                    foreach (var item in pagePlaces.OfType<Dictionary<string, object>>())
                    {
                        string identity = PlaceIdentity(item);
                        if (!discovered.Add(identity)) continue;
                        NearbyPlace place = ReadPlace(item, identity, center, radius, category);
                        if (place == null) continue;
                        NearbyPlace existing;
                        if (!places.TryGetValue(identity, out existing))
                            places[identity] = place;
                        else
                        {
                            existing.Rating = existing.Rating ?? place.Rating;
                            existing.AverageSpend = existing.AverageSpend ?? place.AverageSpend;
                            if (string.IsNullOrEmpty(existing.Cuisine)) existing.Cuisine = place.Cuisine;
                        }
                    }

                    fetched += pagePlaces.Length;
                    double? total = Number(fields, "total");
                    if (total >= 150 || page == MaximumPages - 1) reachedLimit = true;
                    if (discovered.Count == previousCount)
                    {
                        if (total > discovered.Count) reachedLimit = true;
                        break;
                    }
                    if (total.HasValue ? fetched >= total.Value : pagePlaces.Length < PageSize) break;
                }
            }
            return new NearbyResults(NearbyPlace.ByRating(places.Values), reachedLimit);
        }

        private static string PlaceIdentity(Dictionary<string, object> item)
        {
            string id = Value(item, "uid");
            return id.Length == 0 ? Value(item, "name") + "|" + Value(item, "address") : id;
        }

        private static NearbyPlace ReadPlace(Dictionary<string, object> item, string id, MapCenter center, int radius, FoodCategory category)
        {
            string name = Value(item, "name");
            string openingStatus = Value(item, "status");
            if (name.Length == 0 || openingStatus == "已关闭" || openingStatus == "暂停营业") return null;
            var detail = Object(item, "detail_info");
            string type = Value(detail, "type");
            string tag = Value(detail, "classified_poi_tag");
            if (type == "hotel" || type == "life" || tag.StartsWith("购物", StringComparison.Ordinal)) return null;
            var location = Object(item, "location");
            double? lat = Number(location, "lat");
            double? lng = Number(location, "lng");
            double? distance = Number(detail, "distance");
            if (lat.HasValue && lng.HasValue && (lat.Value != 0 || lng.Value != 0))
                distance = center.DistanceTo(lat.Value, lng.Value);
            if (!distance.HasValue || distance.Value < 0 || distance.Value > radius) return null;
            double? rating = Number(detail, "overall_rating");
            string city = Value(item, "city");
            string cuisine = tag.Split(';', '|', '>').LastOrDefault();
            return new NearbyPlace
            {
                Id = id, Name = name, Address = Value(item, "address"), City = city.Length > 0 ? city : center.City,
                Distance = (int)Math.Round(distance.Value), Rating = rating > 0 && rating <= 5 ? rating : null,
                AverageSpend = NearbyPlace.ParseSpend(Value(detail, "price")), Cuisine = cuisine,
                Category = FoodCategory.Classify(name, Value(detail, "brand"), tag, category)
            };
        }

        private async Task<Dictionary<string, object>> GetAsync(string path, string key, CancellationToken token, params string[] parameters)
        {
            var query = new List<string> { "ak=" + Uri.EscapeDataString(key), "output=json" };
            for (int i = 0; i < parameters.Length; i += 2)
                query.Add(parameters[i] + "=" + Uri.EscapeDataString(parameters[i + 1]));
            using (var response = await client.GetAsync(Endpoint + path + "?" + string.Join("&", query), token).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException("百度地图请求失败（HTTP " + (int)response.StatusCode + "）。");
                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                var fields = new JavaScriptSerializer().DeserializeObject(body) as Dictionary<string, object>;
                var status = Value(fields, "status");
                if (status == "0") return fields;
                if (status == "4" || status == "302" || status == "401")
                    throw new InvalidOperationException("百度地图请求受限，请核对地图控制台的服务额度。");
                if (status == "2" || status == "1")
                    throw new InvalidOperationException("百度地图未能解析这次请求，请检查地址或稍后重试（" + status + "）。");
                if (status.Length == 0) throw new InvalidOperationException("百度地图返回的数据格式无法识别。");
                throw new InvalidOperationException("百度地图拒绝查询，请检查服务端 AK、服务权限和校验设置（状态 " + status + "）。");
            }
        }

        private static MapCenter ReadCenter(Dictionary<string, object> location)
        {
            double? lat = Number(location, "lat");
            double? lng = Number(location, "lng");
            if (!lat.HasValue || !lng.HasValue || Math.Abs(lat.Value) > 90 || Math.Abs(lng.Value) > 180)
                throw new InvalidOperationException("无法从地图获取坐标，请填写更具体的地址。");
            return new MapCenter { Latitude = lat.Value, Longitude = lng.Value };
        }

        private static Dictionary<string, object> Object(Dictionary<string, object> fields, string name)
        {
            object value;
            return fields != null && fields.TryGetValue(name, out value) ? value as Dictionary<string, object> : null;
        }

        private static object[] Collection(Dictionary<string, object> fields, string name)
        {
            object value;
            return fields.TryGetValue(name, out value) ? value as object[] ?? new object[0] : new object[0];
        }

        private static string Value(Dictionary<string, object> fields, string name)
        {
            object value;
            return fields != null && fields.TryGetValue(name, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";
        }

        private static double? Number(Dictionary<string, object> fields, string name)
        {
            double number;
            return double.TryParse(Value(fields, name), NumberStyles.Float, CultureInfo.InvariantCulture, out number) &&
                !double.IsNaN(number) && !double.IsInfinity(number) ? (double?)number : null;
        }

        public void Dispose() { client.Dispose(); }
    }
}
