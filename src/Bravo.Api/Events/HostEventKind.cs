namespace Bravo.Api.Events;

// The OpenAPI document has the summary of an enum type but not the summaries of its members, so the summary of the
// type describes each value.
/// <summary>
/// The kind of a host event. <c>Activation</c>: the application was started, either the start that opened the main
/// window or a later start that was handed over to the running instance. The <c>activation</c> member of the event
/// has the data. <c>SettingsReadFailed</c>: the host could not read the user settings file, so it uses the default
/// settings, and the next change of the user options overwrites the file. The host publishes it at most once, when
/// it starts, and the event has no data.
/// </summary>
public enum HostEventKind
{
    Activation,

    SettingsReadFailed,
}
