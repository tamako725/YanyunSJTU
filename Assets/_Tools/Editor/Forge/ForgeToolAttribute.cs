using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace YanyunSJTU.Editor.Forge
{
    /// <summary>
    /// Reflection-driven tool registration attribute (MCP / JSON-RPC style).
    /// Any static method tagged with [ForgeTool] is automatically discovered and exposed
    /// to the YanyunForge Agent Hub without modifying the orchestrator.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class ForgeToolAttribute : Attribute
    {
        public string Name { get; }
        public string Description { get; }
        public string Category { get; }

        public ForgeToolAttribute(string name, string description, string category = "general")
        {
            Name = name;
            Description = description;
            Category = category;
        }
    }

    public sealed class ForgeToolDescriptor
    {
        public string Name;
        public string Description;
        public string Category;
        public MethodInfo Method;
    }

    public static class ForgeToolRegistry
    {
        private static Dictionary<string, ForgeToolDescriptor> cachedTools;

        public static IReadOnlyDictionary<string, ForgeToolDescriptor> GetTools(bool forceRefresh = false)
        {
            if (cachedTools != null && !forceRefresh) return cachedTools;

            cachedTools = new Dictionary<string, ForgeToolDescriptor>(StringComparer.OrdinalIgnoreCase);
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            foreach (Assembly asm in assemblies)
            {
                string asmName = asm.GetName().Name;
                if (!asmName.StartsWith("Tools.") && !asmName.StartsWith("Assembly-CSharp")) continue;

                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }

                if (types == null) continue;
                foreach (Type t in types)
                {
                    if (t == null) continue;
                    MethodInfo[] methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    foreach (MethodInfo m in methods)
                    {
                        ForgeToolAttribute attr = m.GetCustomAttribute<ForgeToolAttribute>();
                        if (attr == null) continue;
                        cachedTools[attr.Name] = new ForgeToolDescriptor
                        {
                            Name = attr.Name,
                            Description = attr.Description,
                            Category = attr.Category,
                            Method = m
                        };
                    }
                }
            }

            return cachedTools;
        }

        public static string ExportSchemaJson()
        {
            var tools = GetTools();
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"tools\":[");
            bool first = true;
            foreach (var kv in tools)
            {
                if (!first) sb.Append(',');
                first = false;
                var d = kv.Value;
                sb.Append("{\"name\":\"").Append(Escape(d.Name))
                  .Append("\",\"category\":\"").Append(Escape(d.Category))
                  .Append("\",\"description\":\"").Append(Escape(d.Description))
                  .Append("\",\"parameters\":[");
                ParameterInfo[] ps = d.Method.GetParameters();
                for (int i = 0; i < ps.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"name\":\"").Append(Escape(ps[i].Name))
                      .Append("\",\"type\":\"").Append(Escape(ps[i].ParameterType.Name))
                      .Append("\",\"optional\":").Append(ps[i].IsOptional ? "true" : "false").Append('}');
                }
                sb.Append("]}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        public static string Invoke(string toolName, string jsonPayload)
        {
            var tools = GetTools();
            if (!tools.TryGetValue(toolName, out ForgeToolDescriptor desc))
            {
                return "{\"ok\":false,\"error\":\"Unknown ForgeTool: " + Escape(toolName) + "\"}";
            }

            try
            {
                ParameterInfo[] ps = desc.Method.GetParameters();
                object result;
                if (ps.Length == 0)
                {
                    result = desc.Method.Invoke(null, null);
                }
                else if (ps.Length == 1 && ps[0].ParameterType == typeof(string))
                {
                    result = desc.Method.Invoke(null, new object[] { jsonPayload ?? string.Empty });
                }
                else
                {
                    return "{\"ok\":false,\"error\":\"Unsupported signature for tool: " + Escape(toolName) + "\"}";
                }

                string str = result as string;
                if (!string.IsNullOrEmpty(str) && (str.TrimStart().StartsWith("{") || str.TrimStart().StartsWith("[")))
                {
                    return str;
                }
                return "{\"ok\":true,\"result\":\"" + Escape(str ?? "done") + "\"}";
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException ?? ex;
                return "{\"ok\":false,\"error\":\"" + Escape(inner.Message) + "\"}";
            }
        }

        public static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }
    }
}
