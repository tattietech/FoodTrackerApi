using Amazon.DynamoDBv2.DataModel;
using Newtonsoft.Json;
using System.Text.Json.Serialization;

namespace foodTrackerApi.Models
{
    public class User : DynamoBaseModel
    {
        [JsonProperty("custom:householdId")]
        [JsonPropertyName("custom:householdId")]
        [DynamoDBProperty("currentHousehold")]
        public string CurrentHousehold { get; set; }

        [JsonProperty("households")]
        [JsonPropertyName("households")]
        [DynamoDBProperty("households")]
        public List<UserHousehold> Households { get; set; } = new List<UserHousehold>();

        [JsonProperty("householdsAsAdmin")]
        [JsonPropertyName("householdsAsAdmin")]
        [DynamoDBProperty("householdsAsAdmin")]
        public List<string> HouseholdsAsAdmin { get; set; } = new List<string>();

        [JsonPropertyName("given_name")]
        [JsonProperty("given_name")]
        [DynamoDBProperty("given_name")]
        public string GivenName { get; set; }

        [JsonPropertyName("family_name")]
        [JsonProperty("family_name")]
        [DynamoDBProperty("family_name")]
        public string FamilyName { get; set; }

        [JsonPropertyName("email")]
        [JsonProperty("email")]
        [DynamoDBProperty("email")]
        public string Email { get; set; }

        [JsonPropertyName("username")]
        [JsonProperty("username")]
        [DynamoDBProperty("username")]
        public string Username { get; set; }

        public static string Identifier => "user";

        public string GenerateId()
        {
            return $"{Identifier}-{Guid.NewGuid()}";
        }
    }
}
