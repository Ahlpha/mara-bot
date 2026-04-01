using Discord;
using Discord.WebSocket;

namespace MG13.Ticket
{
    public class TicketModule
    {
        private static DiscordSocketClient _client = Program._client;
        private const ulong GUILD_ID = 1455008700791001292;
        private const ulong CATEGORY_ID = 1488946530491564144;
        private const ulong LEADER_ROLE_ID = 1455008701168484430;
        private const ulong TICKET_ACCESS_ROLE_ID = 1488962643464032267;

        internal static async Task OnStart()
        {
            await Task.CompletedTask;
        }

        internal static async Task<(bool Success, string Message, ITextChannel? Channel)> CreateTicketForUser(SocketGuild guild, SocketGuildUser targetUser)
        {
            var category = guild.GetCategoryChannel(CATEGORY_ID);
            if (category != null)
            {
                foreach (var channel in category.Channels.OfType<SocketTextChannel>())
                {
                    if (!string.IsNullOrEmpty(channel.Topic) && channel.Topic.StartsWith("TicketOwner:"))
                    {
                        var userIdStr = channel.Topic.Replace("TicketOwner:", "");
                        if (ulong.TryParse(userIdStr, out ulong userId) && userId == targetUser.Id)
                        {
                            var ownerPermission = channel.GetPermissionOverwrite(targetUser);
                            if (!ownerPermission.HasValue || ownerPermission.Value.ViewChannel != PermValue.Deny)
                                return (false, $"{targetUser.Mention} hat bereits ein offenes Ticket: {channel.Mention}", null);
                        }
                    }
                    else if (channel.Name == $"ticket-{targetUser.Username.ToLower()}" && !channel.Name.StartsWith("closed"))
                    {
                        return (false, $"{targetUser.Mention} hat bereits ein offenes Ticket: {channel.Mention}", null);
                    }
                }
            }

            var leaderRole = guild.GetRole(LEADER_ROLE_ID);
            var ticketAccessRole = guild.GetRole(TICKET_ACCESS_ROLE_ID);
            if (category == null || leaderRole == null || ticketAccessRole == null)
                return (false, "Ticket-Konfiguration ist unvollständig.", null);

            var denyPermissions = new OverwritePermissions(viewChannel: PermValue.Deny, sendMessages: PermValue.Deny);
            var allowPermissions = new OverwritePermissions(viewChannel: PermValue.Allow, sendMessages: PermValue.Allow);

            var ticketChannel = await guild.CreateTextChannelAsync($"ticket-{targetUser.Username}", x =>
            {
                x.CategoryId = category.Id;
                x.Topic = $"TicketOwner:{targetUser.Id}";
                x.PermissionOverwrites = new[]
                {
                    new Overwrite(guild.EveryoneRole.Id, PermissionTarget.Role, denyPermissions),
                    new Overwrite(targetUser.Id, PermissionTarget.User, allowPermissions),
                    new Overwrite(ticketAccessRole.Id, PermissionTarget.Role, allowPermissions),
                    new Overwrite(leaderRole.Id, PermissionTarget.Role, allowPermissions)
                };
            });

            var buttons = new ComponentBuilder()
                .WithButton("Ticket Schliessen", "close_ticket", ButtonStyle.Danger)
                .WithButton("Ticket Löschen", "delete_ticket", ButtonStyle.Danger);

            await ticketChannel.SendMessageAsync($"{targetUser.Mention}, dein Ticket wurde erstellt!", components: buttons.Build());

            return (true, $"Ticket für {targetUser.Mention} erstellt: {ticketChannel.Mention}", ticketChannel);
        }

        internal static async Task ButtonExecuted(SocketMessageComponent component)
        {
            var customId = component.Data?.CustomId;
            if (string.IsNullOrWhiteSpace(customId))
            {
                await component.RespondAsync("Ungültige Aktion.", ephemeral: true);
                return;
            }

            var guild = _client.GetGuild(GUILD_ID);
            var user = component.User as SocketGuildUser;
            if (guild == null || user == null)
            {
                await component.RespondAsync("Ungültiger Server oder Benutzer.", ephemeral: true);
                return;
            }
            var safeGuild = guild;
            var safeUser = user;
            if (customId == "open_ticket")
            {
                var result = await CreateTicketForUser(safeGuild, safeUser);
                if (!result.Success)
                {
                    await component.RespondAsync(result.Message, ephemeral: true);
                    return;
                }
                await component.RespondAsync($"Dein Ticket wurde erstellt: {result.Channel!.Mention}", ephemeral: true);
            }
            else if (customId == "close_ticket")
            {
                var interactionTicketChannel = component.Channel as SocketTextChannel;
                if (interactionTicketChannel == null) return;

                bool isTicketChannel = false;

                if (!string.IsNullOrEmpty(interactionTicketChannel.Topic) && interactionTicketChannel.Topic.StartsWith("TicketOwner:"))
                {
                    isTicketChannel = true;
                }
                else if (interactionTicketChannel.CategoryId == CATEGORY_ID)
                {
                    isTicketChannel = true;
                }
                else if (interactionTicketChannel.Name.StartsWith("ticket-") || interactionTicketChannel.Name.StartsWith("closed-"))
                {
                    isTicketChannel = true;
                }

                if (!isTicketChannel)
                {
                    await component.RespondAsync("Dieser Channel ist kein Ticket-Channel", ephemeral: true);
                    return;
                }

                ulong ticketOwnerId = 0;
                SocketGuildUser? ticketOwner = null;

                if (!string.IsNullOrEmpty(interactionTicketChannel.Topic) && interactionTicketChannel.Topic.StartsWith("TicketOwner:"))
                {
                    var userIdStr = interactionTicketChannel.Topic.Replace("TicketOwner:", "").Trim();
                    if (ulong.TryParse(userIdStr, out ulong userId))
                    {
                        ticketOwnerId = userId;
                        ticketOwner = safeGuild.GetUser(userId);
                    }
                }

                if (ticketOwnerId == 0)
                {
                    foreach (var overwrite in interactionTicketChannel.PermissionOverwrites)
                    {
                        if (overwrite.TargetType == PermissionTarget.User && overwrite.TargetId != _client.CurrentUser.Id)
                        {
                            var permissions = overwrite.Permissions;
                            if (permissions.ViewChannel == PermValue.Allow || permissions.ViewChannel == PermValue.Deny)
                            {
                                var possibleOwner = safeGuild.GetUser(overwrite.TargetId);
                                if (possibleOwner != null && !possibleOwner.IsBot && overwrite.TargetId != LEADER_ROLE_ID)
                                {
                                    ticketOwnerId = overwrite.TargetId;
                                    ticketOwner = possibleOwner;
                                    break;
                                }
                                else if (overwrite.TargetId != LEADER_ROLE_ID)
                                {
                                    ticketOwnerId = overwrite.TargetId;
                                }
                            }
                        }
                    }
                }

                if (ticketOwnerId == 0)
                {
                    await component.RespondAsync("Der Ersteller dieses Tickets konnte nicht gefunden werden.", ephemeral: true);
                    return;
                }

                var existingOverwrite = interactionTicketChannel.PermissionOverwrites.FirstOrDefault(x => x.TargetType == PermissionTarget.User && x.TargetId == ticketOwnerId);
                if (existingOverwrite.TargetId != 0 && existingOverwrite.Permissions.ViewChannel == PermValue.Deny)
                {
                    await component.RespondAsync("Das Ticket wurde schon geschlossen.", ephemeral: true);
                    return;
                }

                if (ticketOwner != null)
                {
                    await interactionTicketChannel.AddPermissionOverwriteAsync(ticketOwner, new OverwritePermissions(viewChannel: PermValue.Deny));
                }
                else
                {
                    var restGuild = await _client.Rest.GetGuildAsync(GUILD_ID);
                    var restChannel = await restGuild.GetTextChannelAsync(interactionTicketChannel.Id);
                    await restChannel.AddPermissionOverwriteAsync(await restGuild.GetUserAsync(ticketOwnerId), new OverwritePermissions(viewChannel: PermValue.Deny));
                }

                var currentTicketName = interactionTicketChannel.Name;
                var newName = currentTicketName.StartsWith("ticket-") ? currentTicketName.Replace("ticket-", "closed-") : "closed-" + currentTicketName;

                await interactionTicketChannel.ModifyAsync(x => x.Name = newName);

                var ownerMention = ticketOwner != null ? ticketOwner.Mention : $"<@{ticketOwnerId}>";
                await component.RespondAsync($"Das Ticket wurde für {ownerMention} geschlossen.", ephemeral: false);
                await interactionTicketChannel.SendMessageAsync($"🔒 {safeUser.Mention} hat das Ticket geschlossen.");

                try
                {
                    if (ticketOwner != null)
                    {
                        await ticketOwner.SendMessageAsync($"Dein Ticket wurde von {safeUser.Mention} geschlossen.");
                    }
                    else
                    {
                        var restGuild = await _client.Rest.GetGuildAsync(GUILD_ID);
                        var restUser = await restGuild.GetUserAsync(ticketOwnerId);
                        if (restUser != null)
                        {
                            await restUser.SendMessageAsync($"Dein Ticket wurde von {safeUser.Mention} geschlossen.");
                        }
                    }
                }
                catch
                {
                }
            }
            else if (customId == "delete_ticket")
            {
                var interactionTicketChannel = component.Channel as SocketTextChannel;
                if (interactionTicketChannel == null) return;

                bool isTicketChannel = false;

                if (!string.IsNullOrEmpty(interactionTicketChannel.Topic) && interactionTicketChannel.Topic.StartsWith("TicketOwner:"))
                {
                    isTicketChannel = true;
                }
                else if (interactionTicketChannel.CategoryId == CATEGORY_ID)
                {
                    isTicketChannel = true;
                }
                else if (interactionTicketChannel.Name.StartsWith("ticket-") || interactionTicketChannel.Name.StartsWith("closed-"))
                {
                    isTicketChannel = true;
                }

                if (!isTicketChannel)
                {
                    await component.RespondAsync("Dieser Channel ist kein Ticket-Channel", ephemeral: true);
                    return;
                }

                await component.RespondAsync("Ticket wird gelöscht...", ephemeral: true);
                await interactionTicketChannel.DeleteAsync();
            }
        }
    }
}
