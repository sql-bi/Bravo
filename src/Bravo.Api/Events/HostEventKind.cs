namespace Bravo.Api.Events;

// The OpenAPI document includes the summary of an enum but not the summaries of its members, so the summary
// below describes each value.
/// <summary>
/// The kind of a host event. <c>Activation</c> means that the application was started, either by the launch that
/// opened the main window or by a later launch that was redirected to the running instance. The <c>activation</c>
/// member of the event contains the data. <c>SettingsReadFailed</c> means that the host couldn't read the user
/// settings file, so it's using the default settings, and the next change to the user options will overwrite the
/// file. The host publishes this event at most once, at startup, and the event has no data.
/// </summary>
public enum HostEventKind
{
    Activation,

    SettingsReadFailed,
}
