using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System.Collections.Generic;

namespace ACRVS.Validations.Common
{
    internal class ConfigService
    {
        private readonly IOrganizationService _service;

        private readonly Dictionary<string, Entity> _cache =
            new Dictionary<string, Entity>();

        public ConfigService(
            IOrganizationService service)
        {
            _service = service;
        }

        public Entity Get(string key)
        {
            if (_cache.ContainsKey(key))
            {
                return _cache[key];
            }

            QueryExpression query =
                new QueryExpression(
                    LogicalNames.Configuration);

            query.ColumnSet =
                new ColumnSet(true);

            query.Criteria.AddCondition(
                LogicalNames.Key,
                ConditionOperator.Equal,
                key);

            EntityCollection result =
                _service.RetrieveMultiple(query);

            if (result.Entities.Count == 0)
            {
                throw new InvalidPluginExecutionException(
                    $"Configuration key {key} is missing. Contact your administrator.");
            }

            Entity config =
                result.Entities[0];

            _cache.Add(
                key,
                config);

            return config;
        }

        public string GetValue(string key)
        {
            Entity config = Get(key);

            return config.GetAttributeValue<string>(
                LogicalNames.Value);
        }

        public decimal GetDecimalValue(string key)
        {
            string value = GetValue(key);

            if (!decimal.TryParse(
                value,
                out decimal result))
            {
                throw new InvalidPluginExecutionException(
                    $"Configuration value '{key}' is not a valid decimal.");
            }

            return result;
        }

        public int GetIntValue(string key)
        {
            string value = GetValue(key);

            if (!int.TryParse(
                value,
                out int result))
            {
                throw new InvalidPluginExecutionException(
                    $"Configuration value '{key}' is not a valid integer.");
            }

            return result;
        }
    }
}