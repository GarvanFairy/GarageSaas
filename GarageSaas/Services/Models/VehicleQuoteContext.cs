namespace GarageSaas.Services.Models
{
    public class VehicleQuoteContext
    {
        public int VehicleId { get; set; }
        public string Token { get; set; }
        public int? CustomerId { get; set; }
        public string CustomerName { get; set; }
        public string VehicleDescription { get; set; }
        public string Registration { get; set; }
        public string MakeAndModel { get; set; }
    }
}
