using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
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
            _service = service ?? throw new ArgumentNullException(
            nameof(service));
        }

        public Entity Get(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new InvalidPluginExecutionException(
                    "Configuration key is required.");
            }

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

            if (result.Entities.Count > 1)
            {
                throw new InvalidPluginExecutionException(
                    $"Multiple configuration records found for key '{key}'.");
            }

            Entity config =
                result.Entities[0];

            _cache.Add(
                key,
                config);

            return config;
        }

        public decimal GetDecimalValue(string key)
        {
            Entity config = Get(key);

            decimal? value =
                config.GetAttributeValue<decimal?>(
                    LogicalNames.Value);

            if (!value.HasValue)
            {
                throw new InvalidPluginExecutionException(
                    $"Configuration value '{key}' is missing.");
            }

            return value.Value;
        }

        public int GetIntValue(string key)
        {
            Entity config = Get(key);

            decimal? value =
                config.GetAttributeValue<decimal?>(
                    LogicalNames.Value);

            if (!value.HasValue)
            {
                throw new InvalidPluginExecutionException(
                    $"Configuration value '{key}' is missing.");
            }

            return (int)value.Value;
        }
    }
}