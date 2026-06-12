using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using Amazon.Runtime;
using foodTrackerApi.Interfaces;
using foodTrackerApi.Models;
using foodTrackerApi.Services;
using Newtonsoft.Json;
using System.ComponentModel;
using System.Net;

// Assembly attribute to enable the Lambda function's JSON input to be converted into a .NET class.
[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace foodTrackerApi;

public class Function
{
    private IDynamoService? _dynamoService;
    private HttpClient _client;
    
    public async Task<APIGatewayHttpApiV2ProxyResponse> FunctionHandler(APIGatewayHttpApiV2ProxyRequest request)
    {
        _client = new();
        var gotKey = request.Headers.TryGetValue("authorization", out var key);

        if (!gotKey || key == null)
        {
            return new APIGatewayHttpApiV2ProxyResponse
            {
                StatusCode = (int)HttpStatusCode.Unauthorized,
                Body = "Incorrect Key Provided"
            };
        }

        var path = request.RequestContext?.Http?.Path?.Split("/")?.LastOrDefault(string.Empty);
        var method = request.RequestContext?.Http?.Method;

        _dynamoService = path switch
        {
            "food" => new DynamoService<FoodItem>(FoodItem.Identifier),
            "storage" => new DynamoService<FoodStorage>(FoodStorage.Identifier),
            "household" => new DynamoService<Household>(Household.Identifier),
            "invite" => new DynamoService<HouseholdInvite>(HouseholdInvite.Identifier),
            "user" => new DynamoService<User>(User.Identifier),
            _ => null,
        };

        APIGatewayHttpApiV2ProxyResponse response = new()
        {
            Headers = new Dictionary<string, string>() { { "Content-Type", "application/json" }},
            Body = "Not Found",
            StatusCode = 404
        };

        if (_dynamoService is null)
            return response;

        DynamoServiceResponse serviceResponse = new();
        User user;
        switch (method)
        {
            case "GET":
                user = await GetUserInfo(key);

                if (string.IsNullOrEmpty(user.HouseholdId))
                    break;

                if (path == "food")
                {
                    bool gotStorage = request.QueryStringParameters.TryGetValue("storageId", out var storageId);
                    if (!gotStorage)
                        break;

                    serviceResponse = await _dynamoService.GetFood(storageId);
                    break;
                }
                else if (path == "invite")
                {
                    serviceResponse = await _dynamoService.GetInvites(user.Email);
                    break;
                }
                else if (path == "user")
                {
                    return new APIGatewayHttpApiV2ProxyResponse
                    {
                        StatusCode = 200,
                        Body = JsonConvert.SerializeObject(user)
                    };
                }
                else if (path == "household")
                {
                    serviceResponse = await _dynamoService.GetHousehold(user.CurrentHousehold);
                    break;
                }
                else if (path == "storage")
                {
                    serviceResponse = await _dynamoService.List(user.CurrentHousehold);
                    break;
                }
                

                break;
            case "PUT":
                user = await GetUserInfo(key);

                if (string.IsNullOrEmpty(user.HouseholdId))
                    break;

                if(path == "invite")
                {
                    if (request.QueryStringParameters != null && request.QueryStringParameters.TryGetValue("inviteId", out var inviteId))
                    {
                        request.QueryStringParameters.TryGetValue("accept", out var accept);
                        var inviteResponse = await _dynamoService.GetInvites(user.Email);
                        var invite = new HouseholdInvite();

                        if (inviteResponse.Success)
                        {
                            invite = JsonConvert.DeserializeObject<List<HouseholdInvite>>(inviteResponse.Message)?.Where(i => i.Id == inviteId)?.First();
                        }
                        else
                        {
                            serviceResponse = inviteResponse;
                            break;
                        }

                        LambdaLogger.Log("ACCEPT INVITE VALUE: " + accept);

                        if (accept == "true")
                        {
                            LambdaLogger.Log("INVITE VALUE ID: " + invite.Id);
                            invite.Accepted = true;
                            await UpdateUserHousehold(user, invite.HouseholdId);
                            request.Body = JsonConvert.SerializeObject(invite);
                        }
                        else
                        {
                            serviceResponse = await _dynamoService.Delete(invite.HouseholdId, invite.Id);
                            break;
                        }
                    }
                    else
                    {
                        var invite = JsonConvert.DeserializeObject<HouseholdInvite>(request.Body);
                        // add user details to new invite
                        invite.From.GivenName = user.GivenName;
                        invite.From.FamilyName = user.FamilyName;
                        invite.From.Email = user.Email;
                        request.Body = JsonConvert.SerializeObject(invite);
                    }
                }
                else if (path == "household" && request.QueryStringParameters.TryGetValue("switch", out var switchHousehold))
                {
                    serviceResponse.Message = await this.UpdateUserHousehold(user, switchHousehold);
                    serviceResponse.Success = true;
                    break;
                }

                serviceResponse = await _dynamoService.Put(user.CurrentHousehold, request.Body);
                break;
            case "DELETE":
                if(request.QueryStringParameters != null && request.QueryStringParameters.TryGetValue("id", out var id))
                {
                    user = await GetUserInfo(key);

                    if (string.IsNullOrEmpty(user.HouseholdId))
                        break;

                    if(path == "storage")
                    {
                        serviceResponse = await _dynamoService.DeleteStorage(user.CurrentHousehold, id);
                        break;
                    }

                    serviceResponse = await _dynamoService.Delete(user.CurrentHousehold, id);
                }
                break;
        }

        if (serviceResponse != null)
        {
            response.Body = serviceResponse.Message;
            response.StatusCode = serviceResponse.Success ? 200 : 400;
        }

        return response; 
    }

    private async Task<User> GetUserInfo(string key)
    {
        IDynamoService userService = new DynamoService<User>(User.Identifier);

        var userInfoRequest = new HttpRequestMessage(HttpMethod.Get, "https://foodtracker.auth.eu-west-2.amazoncognito.com/oauth2/userInfo");
        userInfoRequest.Headers.Add("Authorization", key);

        var response = await _client.SendAsync(userInfoRequest);
        response.EnsureSuccessStatusCode();
        var user = JsonConvert.DeserializeObject<User>(await response.Content.ReadAsStringAsync());

        var userResponse = await userService.GetUserByEmail(user.Email);

        if (userResponse.Success)
        {
            user = JsonConvert.DeserializeObject<User>(userResponse.Message);
        }

        if (string.IsNullOrEmpty(user.HouseholdId))
        {
            var household = await UpdateUserHousehold(user);
            user.HouseholdId = household;
            user.CurrentHousehold = household;
        }

        return user;
    }

    private async Task<string> UpdateUserHousehold(User user, string? id = null)
    {
        LambdaLogger.Log($"UPDATEUSERHOUSEHOLD: userId = {user.Id} AND id = {id}");
        var household = new Household();
        IDynamoService houseService = new DynamoService<Household>(Household.Identifier);
        IDynamoService userService = new DynamoService<User>(User.Identifier);

        var userIsAdmin = false;

        user.Id ??= user.GenerateId();

        if (id is null)
        {
            // on first log in create household
            id = $"household-{Guid.NewGuid()}";
            userIsAdmin = true;

            household = new Household
            {
                Id = id,
                HouseholdId = id,
                Name = $"{user.GivenName}'s house",
                UserIds = new List<string>() { user.Id }
            };

            user.Households.Add(new UserHousehold { Id = id, Name = household.Name});
            user.HouseholdsAsAdmin.Add(household.Id);
            user.HouseholdId = household.Id;
            user.CurrentHousehold = household.Id;

            household.UserIds = new List<string>() { user.Id };
        }
        else
        {
            // switching household
            var householdResponse = await houseService.List(id, id);
            household = JsonConvert.DeserializeObject<List<Household>>(householdResponse.Message)?.First();

            if (!household.UserIds.Contains(user.Id))
            {
                household?.UserIds.Add(user.Id);
                user.Households.Add(new UserHousehold { Id = id, Name = household.Name });
            }

            user.CurrentHousehold = household.Id;
        }

        AmazonCognitoIdentityProviderClient cognitoClient = new();
        AdminUpdateUserAttributesRequest request = new()
        {
            UserPoolId = "eu-west-2_xRpVWcjO2",
            Username = user.Username,
            UserAttributes = new List<AttributeType>() { new AttributeType() { Name = "custom:householdId", Value = household.Id } }
        };

        AdminUpdateUserAttributesResponse response = new();
        try
        {
            response = await cognitoClient.AdminUpdateUserAttributesAsync(request);
        }
        catch(Exception ex)
        {
            LambdaLogger.Log("ADDHOUSEHOLD EXCEPTION: " + ex.Message);
            return string.Empty;
        }

        
        await houseService.Put(household.Id, JsonConvert.SerializeObject(household).ToString());

        await userService.Put(user.HouseholdId, JsonConvert.SerializeObject(user).ToString());

        if (response.HttpStatusCode == HttpStatusCode.OK)
        {
            return household.Id;
        }
        else
        {
            return string.Empty;
        }
    }
}

