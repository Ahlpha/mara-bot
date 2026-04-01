using Discord;
using Discord.Commands;
using Discord.Interactions;
using Discord.WebSocket;
using MG13.Commands;
using MG13.Ticket;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using System.Text.Json;

namespace MG13;

public class Program
{
    public static string token = LoadToken();
    public static DiscordSocketClient _client = null!;

    private static string LoadToken()
    {
        const string configPath = "config.json";
        if (!System.IO.File.Exists(configPath))
        {
            var template = new JsonSerializerOptions { WriteIndented = true };
            var obj = new { token = "" };
            System.IO.File.WriteAllText(configPath, System.Text.Json.JsonSerializer.Serialize(obj, template));
            throw new InvalidOperationException("config.json wurde erstellt.");
        }

        using var stream = System.IO.File.OpenRead(configPath);
        var doc = JsonDocument.Parse(stream);
        if (!doc.RootElement.TryGetProperty("token", out var tokenProp) || string.IsNullOrWhiteSpace(tokenProp.GetString()))
            throw new InvalidOperationException("'token' fehlt oder ist leer in config.json.");

        return tokenProp.GetString()!;
    }
    private InteractionService _interactionService = null!;
    private IServiceProvider _services = null!;
    private CommandService _commands = null!;

    public class CustomCommand
    {
        public string Trigger { get; set; } = string.Empty;
        public string Response { get; set; } = string.Empty;
    }

    private List<CustomCommand> _customCommands = new();
    private readonly string CommandFilePath = "commands.json";

    public void LoadCommands()
    {
        if (System.IO.File.Exists(CommandFilePath))
        {
            var json = System.IO.File.ReadAllText(CommandFilePath);
            _customCommands = System.Text.Json.JsonSerializer.Deserialize<List<CustomCommand>>(json) ?? new();
        }
    }

    public void SaveCommands()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(_customCommands, new JsonSerializerOptions { WriteIndented = true });
        System.IO.File.WriteAllText(CommandFilePath, json);
    }

    public static async Task Main(string[] args)
    {
        var program = new Program();
        await program.MainAsync();
    }

    public async Task MainAsync()
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            Console.WriteLine("Discord-Token nicht gesetzt! Bitte Umgebungsvariable DISCORD_TOKEN setzen.");
            return;
        }

        _client = new DiscordSocketClient(new DiscordSocketConfig
        {
            GatewayIntents = GatewayIntents.AllUnprivileged | GatewayIntents.MessageContent | GatewayIntents.GuildMembers | GatewayIntents.Guilds,
            LogLevel = LogSeverity.Info,
            MessageCacheSize = 1024
        });

        _interactionService = new InteractionService(_client.Rest);

        _client.Log += Log;
        _interactionService.Log += Log;
        _client.ButtonExecuted += TicketModule.ButtonExecuted;
        _client.MessageReceived += HandleCommandsAsync;

        _commands = new CommandService();
        _services = ConfigureServices();
        await _commands.AddModulesAsync(Assembly.GetEntryAssembly(), _services);

        await _client.LoginAsync(TokenType.Bot, token);
        await _client.StartAsync();

        _client.Ready += ReadyAsync;
        _client.InteractionCreated += HandleInteractionCreate;

        LoadCommands();
        await Task.Delay(-1);
    }


    private IServiceProvider ConfigureServices()
    {
        return new ServiceCollection()
            .AddSingleton(_client)
            .AddSingleton(_interactionService)
            .AddSingleton(_commands)
            .BuildServiceProvider();
    }

    private async Task ReadyAsync()
    {
        await _interactionService.AddModulesAsync(typeof(Program).Assembly, _services);
        await _interactionService.RegisterCommandsGloballyAsync();
        Logger.LogInformation("Bot ist bereit!");
        await TicketModule.OnStart();
    }

    private async Task HandleCommandsAsync(SocketMessage arg)
    {
        if (arg is not SocketUserMessage message || message.Author.IsBot)
            return;

        int argPos = 0;
        if (!message.HasCharPrefix('!', ref argPos))
            return;

        string contentText = message.Content[argPos..].Trim();
        var parts = contentText.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string cmd = parts[0].ToLower();
        string[] args = parts.Skip(1).ToArray();

        var customCmd = _customCommands.FirstOrDefault(x => x.Trigger == cmd);
        if (customCmd != null)
        {
            await message.Channel.SendMessageAsync(customCmd.Response);
            return;
        }

        if (IsAdmin(message.Author))
        {
            if (cmd == "addcommand" && args.Length > 0)
            {
                string trigger = args[0].ToLower();
                string response = string.Join(" ", args.Skip(1));
                _customCommands.RemoveAll(c => c.Trigger == trigger);
                _customCommands.Add(new CustomCommand { Trigger = trigger, Response = response });
                SaveCommands();
                await message.Channel.SendMessageAsync($"✅ Befehl `!{trigger}` hinzugefügt.");
                return;
            }

            if (cmd == "removecommand" && args.Length >= 1)
            {
                string trigger = args[0].ToLower();
                bool removed = _customCommands.RemoveAll(x => x.Trigger == trigger) > 0;
                SaveCommands();
                await message.Channel.SendMessageAsync(
                    removed ? $"❌ Befehl `!{trigger}` entfernt." : $"⚠️ Kein Befehl `!{trigger}` gefunden.");
                return;
            }

            if (cmd == "reloadcommands")
            {
                LoadCommands();
                await message.Channel.SendMessageAsync("🔁 Befehle neu geladen.");
                return;
            }

            if (cmd == "listcommands")
            {
                if (_customCommands.Count == 0)
                {
                    await message.Channel.SendMessageAsync("⚠️ Es sind keine Commands registriert.");
                    return;
                }

                const int maxFieldsPerPage = 10;
                int totalPages = (int)Math.Ceiling(_customCommands.Count / (double)maxFieldsPerPage);
                int currentPage = 0;

                Embed BuildEmbed(int page)
                {
                    var embed = new EmbedBuilder()
                        .WithTitle($"📜 Custom Commands (Seite {page + 1}/{totalPages})")
                        .WithColor(Color.Blue)
                        .WithTimestamp(DateTimeOffset.Now);

                    var pageCommands = _customCommands
                        .Skip(page * maxFieldsPerPage)
                        .Take(maxFieldsPerPage);

                    foreach (var cmd in pageCommands)
                        embed.AddField($"!{cmd.Trigger}", string.IsNullOrWhiteSpace(cmd.Response) ? "*Leer*" : cmd.Response);

                    return embed.Build();
                }

                var component = new ComponentBuilder()
                    .WithButton("⏮️", "first_page", disabled: currentPage == 0)
                    .WithButton("⬅️", "prev_page", disabled: currentPage == 0)
                    .WithButton("➡️", "next_page", disabled: currentPage == totalPages - 1)
                    .WithButton("⏭️", "last_page", disabled: currentPage == totalPages - 1);

                var messageComponent = await message.Channel.SendMessageAsync(
                    embed: BuildEmbed(currentPage),
                    components: component.Build());

                async Task HandleInteraction(SocketMessageComponent interaction)
                {
                    if (interaction.User.Id != message.Author.Id)
                    {
                        await interaction.RespondAsync("Du darfst diese Buttons nicht verwenden.", ephemeral: true);
                        return;
                    }

                    switch (interaction.Data.CustomId)
                    {
                        case "first_page": currentPage = 0; break;
                        case "prev_page": currentPage = Math.Max(currentPage - 1, 0); break;
                        case "next_page": currentPage = Math.Min(currentPage + 1, totalPages - 1); break;
                        case "last_page": currentPage = totalPages - 1; break;
                    }

                    var newComponent = new ComponentBuilder()
                        .WithButton("⏮️", "first_page", disabled: currentPage == 0)
                        .WithButton("⬅️", "prev_page", disabled: currentPage == 0)
                        .WithButton("➡️", "next_page", disabled: currentPage == totalPages - 1)
                        .WithButton("⏭️", "last_page", disabled: currentPage == totalPages - 1);

                    await interaction.UpdateAsync(msg =>
                    {
                        msg.Embed = BuildEmbed(currentPage);
                        msg.Components = newComponent.Build();
                    });
                }

                _client.ButtonExecuted += HandleInteraction;

                _ = Task.Run(async () =>
                {
                    await Task.Delay(TimeSpan.FromMinutes(2));
                    _client.ButtonExecuted -= HandleInteraction;

                    var disabledComponent = new ComponentBuilder()
                        .WithButton("⏮️", "first_page", disabled: true)
                        .WithButton("⬅️", "prev_page", disabled: true)
                        .WithButton("➡️", "next_page", disabled: true)
                        .WithButton("⏭️", "last_page", disabled: true);

                    await messageComponent.ModifyAsync(msg =>
                    {
                        msg.Components = disabledComponent.Build();
                    });
                });

                return;
            }
        }
    }

    private bool IsAdmin(SocketUser user)
    {
        if (user is not SocketGuildUser guildUser)
            return false;

        var adminRoleIds = new ulong[] { 1169414207708606534, 668553924109926439 };
        return guildUser.Roles.Any(role => adminRoleIds.Contains(role.Id));
    }

    private async Task HandleInteractionCreate(SocketInteraction interaction)
    {
        try
        {
            var context = new SocketInteractionContext(_client, interaction);
            await FunctionProxy.RunAsync(async () =>
            {
                await _interactionService.ExecuteCommandAsync(context, _services);
            });
        }
        catch (Exception ex)
        {
            Logger.LogError($"{ex}");
            if (interaction.Type is InteractionType.ApplicationCommand)
            {
                await FunctionProxy.RunAsync(async () =>
                {
                    await interaction.GetOriginalResponseAsync().ContinueWith(async (msg) => await msg.Result.DeleteAsync());
                });
            }
        }
    }

    private Task Log(LogMessage msg)
    {
        Logger.LogInformation("DISCORD " + msg.ToString());
        return Task.CompletedTask;
    }

}