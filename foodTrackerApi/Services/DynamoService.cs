using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DataModel;
using Amazon.DynamoDBv2.DocumentModel;
using Amazon.DynamoDBv2.Model;
using foodTrackerApi.Interfaces;
using foodTrackerApi.Models;
using Newtonsoft.Json;
using System.Net;

namespace foodTrackerApi.Services
{
    public class DynamoService<T> : IDynamoService
    {
        protected string? tableName;
        protected AmazonDynamoDBClient client;
        protected DynamoDBContext context;
        private string identifier;
        private readonly Table table;

        public DynamoService(string identifier)
        {
            tableName = Environment.GetEnvironmentVariable("FOOD_TRACKER_TABLE_NAME");
            client = new AmazonDynamoDBClient();
            context = new DynamoDBContext(client);
            this.identifier = identifier;
            table = Table.LoadTable(client, "food-tracker-db");
        }

        private async Task<List<T>> ListItems<T>(string household, string? id = null)
        {
            QueryRequest request = new QueryRequest
            {
                TableName = tableName,
                KeyConditionExpression = "householdId = :householdId",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                    {
                        {":householdId", new AttributeValue { S =  household.ToString()}}
                    }
            };

            if (!string.IsNullOrEmpty(id))
            {
                request.KeyConditionExpression = "householdId = :householdId AND id = :id";
                request.ExpressionAttributeValues.Add(":id", new AttributeValue { S = id });
            }
            else
            {
                request.KeyConditionExpression = "householdId = :householdId AND begins_with(id, :idStart)";
                request.ExpressionAttributeValues.Add(":idStart", new AttributeValue { S = identifier });
            }

            var dbResponse = await client.QueryAsync(request);
            List<T> items = new();

            foreach (var item in dbResponse.Items)
            {
                var doc = Document.FromAttributeMap(item);
                var mappedItem = context.FromDocument<T>(doc);

                items.Add(mappedItem);
            }

            return items;
        }

        public async Task<DynamoServiceResponse> List(string household, string? id = null)
        {
            try
            {
                var items = await ListItems<T>(household, id);
                return DynamoServiceResponse.ReturnSuccess(JsonConvert.SerializeObject(items));
            }
            catch(Exception ex)
            {
                return DynamoServiceResponse.ReturnFailure(ex.Message);
            }
        }

        public async Task<DynamoServiceResponse> Put(string household, string item)
        {
            try
            {
                var itemObject = JsonConvert.DeserializeObject<T>(item);

                if (itemObject == null)
                    return DynamoServiceResponse.ReturnFailure("Item not formatted correctly");

                (itemObject as DynamoBaseModel).HouseholdId = household;

                if(string.IsNullOrEmpty((itemObject as DynamoBaseModel).Id))
                {
                    (itemObject as DynamoBaseModel).Id = $"{identifier}-{Guid.NewGuid()}";
                }

                var doc = context.ToDocument<T>(itemObject);

                await table.PutItemAsync(doc);

                return DynamoServiceResponse.ReturnSuccess(JsonConvert.SerializeObject(itemObject));
            }
            catch(Exception ex)
            {
                return DynamoServiceResponse.ReturnFailure(ex.Message);
            }
        }

        public async Task<DynamoServiceResponse> Delete(string household, string id)
        {
            try
            {
                await table.DeleteItemAsync(household, id);
                return DynamoServiceResponse.ReturnSuccess("Deleted");
            }
            catch(Exception ex)
            {
                return DynamoServiceResponse.ReturnFailure(ex.Message);
            }
        }

        public async Task<DynamoServiceResponse> DeleteStorage(string household, string storageId)
        {
            try
            {
                var storageBatchDelete = context.CreateBatchWrite<FoodStorage>();

                identifier = "food";
                var foodItemsInStorage = await ListItems<FoodItem>(household, storageId);

                if(foodItemsInStorage != null && foodItemsInStorage.Count > 0)
                {
                    foreach (var item in foodItemsInStorage)
                    {
                        storageBatchDelete.AddDeleteKey(item.HouseholdId, item.Id);
                    }
                }

                await table.DeleteItemAsync(household, storageId);
                await storageBatchDelete.ExecuteAsync();

                return DynamoServiceResponse.ReturnSuccess("Deleted");
            }
            catch (Exception ex)
            {
                return DynamoServiceResponse.ReturnFailure(ex.Message);
            }
        }

        public async Task<DynamoServiceResponse> GetFood(string storageid)
        {
            QueryRequest queryRequest = new QueryRequest
            {
                TableName = tableName,
                IndexName = "food-index",
                KeyConditionExpression = "storageid = :storageid",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                    {
                        {":storageid", new AttributeValue { S =  storageid}},
                    },
                ScanIndexForward = true
            };

            var dbResponse = await client.QueryAsync(queryRequest);

            List<T> items = new();

            foreach (var item in dbResponse.Items)
            {
                var doc = Document.FromAttributeMap(item);
                var mappedItem = context.FromDocument<T>(doc);

                items.Add(mappedItem);
            }

            return DynamoServiceResponse.ReturnSuccess(JsonConvert.SerializeObject(items));
        }

        public async Task<DynamoServiceResponse> GetInvites(string recipient)
        {
            QueryRequest queryRequest = new QueryRequest
            {
                TableName = tableName,
                IndexName = "recipient-index",
                KeyConditionExpression = "recipient = :recipient",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                    {
                        {":recipient", new AttributeValue { S =  recipient}},
                    },
                ScanIndexForward = true
            };

            var dbResponse = await client.QueryAsync(queryRequest);

            List<T> items = new();

            foreach (var item in dbResponse.Items)
            {
                var doc = Document.FromAttributeMap(item);
                var mappedItem = context.FromDocument<T>(doc);

                items.Add(mappedItem);
            }

            return DynamoServiceResponse.ReturnSuccess(JsonConvert.SerializeObject(items));
        }

        public async Task<DynamoServiceResponse> GetUserByEmail(string email)
        {
            QueryRequest queryRequest = new QueryRequest
            {
                TableName = tableName,
                IndexName = "user-index",
                KeyConditionExpression = "email = :email",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                    {
                        {":email", new AttributeValue { S =  email}},
                    },
                ScanIndexForward = true
            };

            var dbResponse = await client.QueryAsync(queryRequest);

            if (dbResponse.Items.Count == 0)
            {
                return DynamoServiceResponse.ReturnFailure("No user found");
            }

            var doc = Document.FromAttributeMap(dbResponse.Items.FirstOrDefault());
            var user = context.FromDocument<T>(doc);

            return DynamoServiceResponse.ReturnSuccess(JsonConvert.SerializeObject(user));
        }

        private async Task<User> GetUserById(string id)
        {
            QueryRequest queryRequest = new QueryRequest
            {
                TableName = tableName,
                IndexName = "id-index",
                KeyConditionExpression = "id = :id",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                    {
                        {":id", new AttributeValue { S =  id}},
                    },
                ScanIndexForward = true
            };

            var dbResponse = await client.QueryAsync(queryRequest);

            var doc = Document.FromAttributeMap(dbResponse.Items.FirstOrDefault());
            return context.FromDocument<User>(doc);
        }

        public async Task<DynamoServiceResponse> GetHousehold(string id)
        {
            var householdResponse = await ListItems<Household>(id);
            var household = householdResponse.First();
            household.Users = new List<User>();
            foreach (var userId in household.UserIds)
            {
                var user = await GetUserById(userId);

                if (user != null)
                {
                    household.Users.Add(user);
                }
            }

            return DynamoServiceResponse.ReturnSuccess(JsonConvert.SerializeObject(household));
        }
    }
}

