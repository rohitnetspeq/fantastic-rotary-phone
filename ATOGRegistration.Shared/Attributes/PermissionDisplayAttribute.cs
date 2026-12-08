using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Shared.Attributes
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public class PermissionDisplayAttribute : Attribute
    {
        public string DisplayName { get; }

        public PermissionDisplayAttribute(string displayName)
        {
            DisplayName = displayName;
        }
    }
}
