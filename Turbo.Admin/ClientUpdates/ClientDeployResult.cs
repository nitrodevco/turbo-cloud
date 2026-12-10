namespace Turbo.Admin.ClientUpdates;

/// <summary>How the call to the client's deploy address ended.</summary>
internal enum ClientDeployResult
{
    /// <summary>The address answered with a success status.</summary>
    Sent,

    /// <summary>The hotel has no deploy address, or one that is not a web address.</summary>
    NotConfigured,

    /// <summary>The address answered with another status.</summary>
    Refused,

    /// <summary>The address did not answer in time, or could not be reached.</summary>
    Failed,
}
