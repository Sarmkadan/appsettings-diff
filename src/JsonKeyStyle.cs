namespace AppsettingsDiff
{
    /// <summary>
    /// Key convention used by <see cref="JsonConfigReader"/> when flattening JSON documents.
    /// </summary>
    public enum JsonKeyStyle
    {
        /// <summary>
        /// Nested object members are joined with '.' and array elements use bracket indexes,
        /// for example <c>Logging.LogLevel.Default</c> and <c>Items[0].Name</c>. This is the default.
        /// </summary>
        Dotted,

        /// <summary>
        /// Nested object members are joined with ':' and array elements become index segments,
        /// for example <c>Logging:LogLevel:Default</c> and <c>Items:0:Name</c>. This matches the keys
        /// produced by ASP.NET Core configuration, <see cref="EnvVarOverlay"/> and <see cref="JsonPatchOperation.FromConfigKey"/>.
        /// Property names containing ':' cannot be represented and cause a <see cref="System.FormatException"/>.
        /// </summary>
        AspNet
    }
}
