namespace foodTrackerApi.Models
{
    using Amazon.DynamoDBv2.DataModel;
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using System.Threading.Tasks;

    public class UserHousehold : DynamoBaseModel
    {
        [DynamoDBProperty("name")]
        public string Name { get; set; }

        [DynamoDBProperty("isAdmin")]
        public bool IsAdmin { get; set; }

        public static string Identifier => "user-household";
    }
}
