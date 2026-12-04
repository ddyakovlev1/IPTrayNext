namespace IPTray.Net
{
    public sealed class IpInfo
    {
        public string Ip = "";
        public string Country = "";
        public string CountryCode = "";
        public string City = "";
        public string TimeZone = "";
        public int? TimeZoneOffset;

        public string Location
        {
            get
            {
                if (string.IsNullOrEmpty(Country))
                    return City ?? "";
                if (string.IsNullOrEmpty(City))
                    return Country;
                return Country + ", " + City;
            }
        }
    }
}
