namespace Bastion.Host;

// What an LLM client is told about the server when it connects; each tool describes its own data.
public static class McpInstructions
{
    public const string Text =
        "Bastion is a personal headquarters: its modules collect data for one person and show it in a web UI. These tools "
        + "read the same data and statistics the UI shows and never change anything. A tool's name starts with its module "
        + "(e.g. housing_). Every statistic says how it is computed, how many items it counts and which it leaves out.";
}
