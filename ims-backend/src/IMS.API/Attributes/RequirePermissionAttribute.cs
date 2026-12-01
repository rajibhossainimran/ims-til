using System;
using IMS.API.Filters;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Attributes
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public class RequirePermissionAttribute : TypeFilterAttribute
    {
        public RequirePermissionAttribute(string feature, string action) : base(typeof(PermissionAuthorizationFilter))
        {
            Arguments = new object[] { feature, action };
        }
    }
}
