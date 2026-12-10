using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace RestaurantReviews
{
    internal static class CampusStores
    {
        public const string Address = "浙江省杭州市西湖区保俶北路92号";
        public const string Title = "浙江工商大学教工路校区 · 东门";
        public const string Date = "2026-11-30";
        public const string FoodProfileDate = "2026-12-01";
        public const int MaxKilometers = 3;

        internal static readonly MapCenter Center = new MapCenter
        {
            Latitude = 30.2917214, Longitude = 120.1478803, Address = Address, City = "杭州"
        };

        private static readonly List<NearbyPlace> Places = LoadPlaces();
        internal static IEnumerable<NearbyPlace> AllPlaces { get { return Places; } }

        public static bool Matches(string city, string address)
        {
            if (city != "杭州" && city != "杭州市" && city != "浙江省杭州市") return false;
            string localAddress = address.Replace(" ", "").Replace("浙江省", "").Replace("杭州市", "").Replace("西湖区", "");
            return localAddress == "保俶北路92号" || localAddress == "浙江工商大学教工路校区" ||
                localAddress == "浙江工商大学教工路校区东门" || localAddress == "浙江工商大学-东门";
        }

        public static NearbyResults Within(int meters)
        {
            return new NearbyResults(Places.Where(place => place.Distance <= meters).ToList(), false);
        }

        private static List<NearbyPlace> LoadPlaces()
        {
            var places = new List<NearbyPlace>();
            var categories = FoodCategory.All.ToDictionary(category => category.Name);
            using (var reader = new StreamReader(typeof(CampusStores).Assembly.GetManifestResourceStream("CampusStores.tsv")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    string[] fields = line.Split('\t');
                    double latitude = double.Parse(fields[4], CultureInfo.InvariantCulture);
                    double longitude = double.Parse(fields[5], CultureInfo.InvariantCulture);
                    double rating;
                    places.Add(new NearbyPlace
                    {
                        Id = fields[0], Name = fields[1], Category = categories[fields[2]], Address = fields[3], City = Center.City,
                        Rating = double.TryParse(fields[6], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out rating)
                            ? (double?)rating : null,
                        AverageSpend = fields.Length > 7 ? NearbyPlace.ParseSpend(fields[7]) : null,
                        Cuisine = fields.Length > 8 ? fields[8] : null,
                        Distance = (int)Math.Round(Center.DistanceTo(latitude, longitude)),
                        SourceUrl = "https://map.baidu.com/mobile/webapp/place/detail/qt%3Dninf%26uid%3D" + Uri.EscapeDataString(fields[0]) + "/"
                    });
                }
            }
            return NearbyPlace.ByRating(places);
        }
    }
}
