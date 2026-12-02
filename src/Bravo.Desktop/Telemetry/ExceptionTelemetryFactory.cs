using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility.Implementation;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Creates the Application Insights exception telemetry item for an exception chain.
/// </summary>
internal static class ExceptionTelemetryFactory
{
    /// <summary>
    /// Creates the item from <paramref name="chain"/>, whose texts <see cref="ExceptionChain"/> already redacted,
    /// with the context values of <paramref name="context"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="traceId"/> becomes the operation ID of the item: it is the trace ID of the log records of the
    /// operation that failed, so the item can be matched to those log records. It can be <see langword="null"/>.
    /// </remarks>
    public static ExceptionTelemetry Create(
        IReadOnlyList<ExceptionLink> chain,
        TelemetryContext context,
        string? traceId)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(context);

        // The item is built from ExceptionDetailsInfo objects, never from an Exception: the SDK would convert the
        // Exception itself and send its message and its source file paths unredacted. This is the only code that
        // creates an exception item, for the host and for the crash reporter.
        var details = chain.Select(link => new ExceptionDetailsInfo(
            link.Id,
            link.OuterId,
            link.TypeName,
            link.Message,
            link.HasFullStack,
            stack: null,
            link.Frames.Select(frame => new StackFrame(
                frame.Assembly,
                frame.FileName,
                frame.Level,
                frame.Line,
                frame.Method))));
        var item = new ExceptionTelemetry(
            details,
            severityLevel: null,
            problemId: null,
            new Dictionary<string, string>(context.Properties),
            new Dictionary<string, double>());

        item.Context.User.Id = context.UserId;
        item.Context.Session.Id = context.SessionId;
        item.Context.Device.OperatingSystem = context.OperatingSystem;
        item.Context.Component.Version = context.Version;
        item.Context.Operation.Id = traceId;

        // Both properties are set: the SDK fills an empty RoleInstance with the host name of the computer, and an
        // empty NodeName too when RoleInstance has a value.
        item.Context.Cloud.RoleInstance = context.RoleInstance;
        item.Context.GetInternalContext().NodeName = context.RoleInstance;

        return item;
    }
}
