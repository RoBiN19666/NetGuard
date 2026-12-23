using System.Web.Script.Serialization;

namespace NetGuard
{
    /// <summary>
    /// Thin wrapper around JavaScriptSerializer so that the projects do not
    /// need any third-party JSON dependency.
    /// </summary>
    public static class Json
    {
        public static string Serialize(object value)
        {
            return new JavaScriptSerializer().Serialize(value);
        }

        public static T Deserialize<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            return new JavaScriptSerializer().Deserialize<T>(json);
        }
    }
}
