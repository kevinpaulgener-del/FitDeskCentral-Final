using System;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FitDeskCentral
{
    public static class Db
    {
        // Same address you use in Compass.
        private const string ConnectionString =
            "mongodb://localhost:27017/?directConnection=true&serverSelectionTimeoutMS=3000";

        public static readonly MongoClient Client = new MongoClient(ConnectionString);
        public static readonly IMongoDatabase Database = Client.GetDatabase("fitdesk");

        // True if the app can reach MongoDB, false if not.
        public static async Task<bool> TestAsync()
        {
            try
            {
                await Database.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));
                return true;
            }
            catch
            {
                return false;
            }
        }

        // How many documents a collection holds (used for the startup check).
        public static async Task<long> CountAsync(string collection)
        {
            return await Database.GetCollection<BsonDocument>(collection)
                .CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty);
        }
    }
}
