using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using MG13.Ticket;
using System.Globalization;

namespace MG13.Commands
{
    public class AllCommands : InteractionModuleBase<SocketInteractionContext>
    {
        private const ulong FRAKBANK_CHANNEL_ID = 1488946474124312766;
        private const ulong FRAKBANK_ALLOWED_ROLE_1 = 1486692412029145148;
        private const ulong FRAKBANK_ALLOWED_ROLE_2 = 1455008701168484430;
        private const ulong LEADER_ROLE_ID = 1455008701168484430;

        public enum FrakbankBuchungstyp
        {
            Einzahlung,
            Auszahlung
        }

        [SlashCommand("frakbank", "Bucht eine Ein- oder Auszahlung in der Fraktionsbank")]
        public async Task Frakbank(
            [Summary("ein_auszahlung", "Einzahlung oder Auszahlung")]
            FrakbankBuchungstyp einAuszahlung,
            [Summary("summe", "Betrag")]
            decimal summe,
            [Summary("grund", "Grund der Buchung")]
            string grund)
        {
            var executor = Context.User as SocketGuildUser;
            if (executor == null)
                return;

            var hasFrakbankRole = executor.Roles.Any(r => r.Id == FRAKBANK_ALLOWED_ROLE_1 || r.Id == FRAKBANK_ALLOWED_ROLE_2);
            if (!hasFrakbankRole)
            {
                await RespondAsync("Du hast keine Berechtigung.", ephemeral: true);
                return;
            }

            if (summe <= 0)
            {
                await RespondAsync("Die Summe muss größer als 0 sein.", ephemeral: true);
                return;
            }

            var targetChannel = Context.Client.GetChannel(FRAKBANK_CHANNEL_ID) as ITextChannel;
            if (targetChannel == null)
            {
                await RespondAsync("Fraktionsbank-Channel konnte nicht gefunden werden.", ephemeral: true);
                return;
            }

            await DeferAsync(ephemeral: true);

            var currentBalance = await GetCurrentFrakbankBalanceAsync(targetChannel);
            var delta = einAuszahlung == FrakbankBuchungstyp.Einzahlung ? summe : -summe;
            var newBalance = currentBalance + delta;

            if (newBalance < 0)
            {
                await FollowupAsync("Die Auszahlung würde den Kontostand unter 0 bringen.", ephemeral: true);
                return;
            }

            var formattedSum = FormatMoney(summe);
            var actionText = einAuszahlung == FrakbankBuchungstyp.Einzahlung ? "eingezahlt" : "ausgezahlt";

            await targetChannel.SendMessageAsync(
                $"{executor.DisplayName} hat {formattedSum} {actionText}! ({grund})");

            await DeleteOldFrakbankEmbedsAsync(targetChannel);

            var balanceEmbed = new EmbedBuilder()
                .WithTitle("Fraktionsbank Kontostand")
                .WithDescription($"Aktueller Kontostand: **{FormatMoney(newBalance)}**")
                .WithColor(newBalance == 0 ? Color.LightGrey : Color.Green)
                .WithTimestamp(DateTimeOffset.Now)
                .Build();

            await targetChannel.SendMessageAsync(embed: balanceEmbed);
            await FollowupAsync("Fraktionsbank-Buchung wurde geloggt.", ephemeral: true);
        }

        [SlashCommand("setfrakbank", "Setzt den Fraktionsbank-Kontostand auf einen festen Wert")]
        public async Task SetFrakbank(
            [Summary("amount", "Neuer Kontostand")]
            decimal amount)
        {
            var executor = Context.User as SocketGuildUser;
            if (executor == null)
                return;

            var hasFrakbankRole = executor.Roles.Any(r => r.Id == FRAKBANK_ALLOWED_ROLE_1 || r.Id == FRAKBANK_ALLOWED_ROLE_2);
            if (!hasFrakbankRole)
            {
                await RespondAsync("Du hast keine Berechtigung.", ephemeral: true);
                return;
            }

            if (amount < 0)
            {
                await RespondAsync("Der Kontostand darf nicht kleiner als 0 sein.", ephemeral: true);
                return;
            }

            var targetChannel = Context.Client.GetChannel(FRAKBANK_CHANNEL_ID) as ITextChannel;
            if (targetChannel == null)
            {
                await RespondAsync("Fraktionsbank-Channel konnte nicht gefunden werden.", ephemeral: true);
                return;
            }

            await DeferAsync(ephemeral: true);

            var oldBalance = await GetCurrentFrakbankBalanceAsync(targetChannel);
            var newBalance = amount;

            await targetChannel.SendMessageAsync(
                $"{executor.DisplayName} hat den Fraktionsbank-Kontostand von {FormatMoney(oldBalance)} auf {FormatMoney(newBalance)} gesetzt.");

            await DeleteOldFrakbankEmbedsAsync(targetChannel);

            var balanceEmbed = new EmbedBuilder()
                .WithTitle("Fraktionsbank Kontostand")
                .WithDescription($"Aktueller Kontostand: **{FormatMoney(newBalance)}**")
                .WithColor(newBalance == 0 ? Color.LightGrey : Color.Green)
                .WithTimestamp(DateTimeOffset.Now)
                .Build();

            await targetChannel.SendMessageAsync(embed: balanceEmbed);
            await FollowupAsync($"Fraktionsbank-Kontostand wurde auf {FormatMoney(newBalance)} gesetzt.", ephemeral: true);
        }

        private static string FormatMoney(decimal value)
        {
            return $"{value.ToString("N0", CultureInfo.GetCultureInfo("de-DE"))}$";
        }

        private static async Task<decimal> GetCurrentFrakbankBalanceAsync(ITextChannel channel)
        {
            var messages = await channel.GetMessagesAsync(100).FlattenAsync();
            var bankEmbedMessage = messages
                .Where(m => m.Author.Id == Program._client.CurrentUser.Id && m.Embeds.Count > 0)
                .OrderByDescending(m => m.Timestamp)
                .FirstOrDefault(m => string.Equals(m.Embeds.First().Title, "Fraktionsbank Kontostand", StringComparison.OrdinalIgnoreCase));

            if (bankEmbedMessage == null)
                return 0m;

            var desc = bankEmbedMessage.Embeds.First().Description;
            if (string.IsNullOrWhiteSpace(desc))
                return 0m;

            var numeric = new string(desc.Where(c => char.IsDigit(c) || c == '.' || c == ',').ToArray());
            if (string.IsNullOrWhiteSpace(numeric))
                return 0m;

            numeric = numeric.Replace(".", string.Empty).Replace(',', '.');
            return decimal.TryParse(numeric, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0m;
        }

        private static async Task DeleteOldFrakbankEmbedsAsync(ITextChannel channel)
        {
            var messages = await channel.GetMessagesAsync(200).FlattenAsync();
            var oldEmbeds = messages
                .Where(m => m.Author.Id == Program._client.CurrentUser.Id && m.Embeds.Count > 0)
                .Where(m => string.Equals(m.Embeds.First().Title, "Fraktionsbank Kontostand", StringComparison.OrdinalIgnoreCase));

            foreach (var oldEmbed in oldEmbeds)
            {
                await oldEmbed.DeleteAsync();
            }
        }



        [SlashCommand("forceticket", "Erstellt ein Ticket für einen angegebenen Benutzer (nur Leader)")]
        public async Task ForceTicket([Summary("benutzer", "Der Benutzer, für den das Ticket erstellt wird")] IUser user)
        {
            var executor = Context.User as SocketGuildUser;
            if (executor == null) return;

            var leaderRole = Context.Guild.GetRole(LEADER_ROLE_ID);
            if (leaderRole == null || !executor.Roles.Contains(leaderRole))
            {
                await RespondAsync("Du hast keine Berechtigung. (Nur Leader)", ephemeral: true);
                return;
            }

            var targetUser = Context.Guild.GetUser(user.Id);
            if (targetUser == null)
            {
                await RespondAsync("Benutzer nicht gefunden.", ephemeral: true);
                return;
            }

            await DeferAsync(ephemeral: true);

            var result = await TicketModule.CreateTicketForUser(Context.Guild as SocketGuild ?? throw new InvalidOperationException(), targetUser);
            await FollowupAsync(result.Message, ephemeral: true);
        }

        [SlashCommand("sendticketembed", "Sendet das embed zum erstellen eines Tickets in einen Angegebenen Channel")]
        public async Task sendTicketEmbed([Summary("channel", "Channel")] IMessageChannel channel)
        {
            var user = Context.User as SocketGuildUser;
            if (user == null) return;
            var leaderRole = Context.Guild.GetRole(LEADER_ROLE_ID);
            var itRole = Context.Guild.GetRole(1455008700791001298);
            if (!user.Roles.Contains(leaderRole) || !user.Roles.Contains(itRole))
            {
                await RespondAsync("Du hast keine Berechtigung.", ephemeral: true);
                return;
            }


            var embedChannel = Context.Client.GetChannel(channel.Id) as ITextChannel;
            if (embedChannel == null)
            {
                await RespondAsync("Ungültiger Channel.", ephemeral: true);
                return;
            }

            var embed = new EmbedBuilder()
                .WithTitle("Leader Tickets")
                .WithDescription("Klicke auf den Button, um ein Ticket zu erstellen.")
                .WithColor(Color.Blue)
                .Build();

            var bulder = new ComponentBuilder()
                .WithButton("Ticket eröffnen", "open_ticket", ButtonStyle.Success);

            await embedChannel.SendMessageAsync(embed: embed, components: bulder.Build());
            await RespondAsync("Embed gesendet", ephemeral: true);
        }
    }
}
