using System.Text.Json.Serialization;

namespace ClaudeBlinker.Models;

public class SessionState
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("session_id")]
    public string SessionId { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = "running";

    [JsonPropertyName("cwd")]
    public string Cwd { get; set; } = string.Empty;

    [JsonPropertyName("project_name")]
    public string? ProjectName { get; set; }

    [JsonPropertyName("hook_event")]
    public string? HookEvent { get; set; }

    [JsonPropertyName("pid")]
    public int? Pid { get; set; }

    [JsonPropertyName("terminal_hwnd")]
    public long? TerminalHwnd { get; set; }

    [JsonPropertyName("last_prompt_excerpt")]
    public string? LastPromptExcerpt { get; set; }

    [JsonPropertyName("started_at")]
    public DateTimeOffset StartedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset UpdatedAt { get; set; }

    [JsonPropertyName("acked_at")]
    public DateTimeOffset? AckedAt { get; set; }

    [JsonPropertyName("error_message")]
    public string? ErrorMessage { get; set; }

    [JsonPropertyName("transcript_path")]
    public string? TranscriptPath { get; set; }
}
