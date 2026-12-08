using Microsoft.Xrm.Sdk;

namespace ACRVS.Validations.Common
{
    public static class PluginHelpers
    {
        public static Entity GetTargetEntity(
            IPluginExecutionContext context)
        {
            if (context.InputParameters.Contains("Target") &&
                context.InputParameters["Target"] is Entity entity)
            {
                return entity;
            }

            return null;
        }

        public static Entity GetPostImage(
            IPluginExecutionContext context,
            string imageName = "PostImage")
        {
            if (context.PostEntityImages.Contains(imageName))
            {
                return context.PostEntityImages[imageName];
            }

            return null;
        }

        public static Entity GetPreImage(
            IPluginExecutionContext context,
            string imageName = "PreImage")
        {
            if (context.PreEntityImages.Contains(imageName))
            {
                return context.PreEntityImages[imageName];
            }

            return null;
        }
    }
}
