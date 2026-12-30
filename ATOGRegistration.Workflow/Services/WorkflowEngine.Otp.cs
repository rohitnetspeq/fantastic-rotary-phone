using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using System.Security.Cryptography;
using System.Text;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// One-time codes for buttons that ask for one (ActionDefinition.Otp): sent by a host provider (IWorkflowOtpProvider)
    /// and checked when the action is taken. Only a hash of the code is kept.
    /// </summary>
    public partial class WorkflowEngine
    {
        public Task<WorkflowResult<OtpChallengeDto>> RequestActionOtpAsync(RequestActionOtpRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrEmpty(actor.UserId))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "Sign in to receive a one-time code.");

                var task = await LoadOpenTaskAsync(request.TaskId, cancellationToken);
                var run = await LoadRunAsync(task.Instance, actor, cancellationToken);
                var node = run.Workflow.GetNode(task.NodeId);

                // The same checks as taking the action: available, allowed for this application and this user
                var waitOfficer = task.TaskType == WfTaskType.External && node.Type == NodeTypes.WaitForEvent && task.AssignedToId != actor.UserId;
                var action = (waitOfficer ? WorkflowWaitOfficers.Actions(node) : GetTaskActions(task, node)).FirstOrDefault(a => a.Key == request.ActionKey)
                    ?? throw new WorkflowException(WorkflowErrorCode.Validation, $"Action '{request.ActionKey}' is not available on this step.");
                if (action.Otp == null)
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"'{action.Label}' does not ask for a one-time code.");
                if (!await AllowsAsync(run, action.Condition, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"'{action.Label}' is not available for this application.");
                if (waitOfficer)
                {
                    if (!await WorkflowWaitOfficers.CanActAsync(_directory, node, run.Instance, await JurisdictionAsync(run, cancellationToken), actor.UserId, cancellationToken))
                        throw new WorkflowException(WorkflowErrorCode.Forbidden, "You are not one of the officers who may act while this application waits.");
                }
                else
                    await AuthorizeAsync(task, run, actor, cancellationToken);

                var otp = action.Otp;
                var provider = OtpProvider(otp.Channel)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, string.IsNullOrWhiteSpace(otp.Channel)
                        ? "One-time codes are not set up on this site. Contact the administrator."
                        : $"One-time codes by '{otp.Channel}' are not set up on this site. Contact the administrator.");

                var now = DateTime.UtcNow;
                var open = await _db.utblWfOtpChallenges
                    .Where(c => c.TaskId == task.Id && c.ActionKey == action.Key && c.UserId == actor.UserId && c.UsedOn == null)
                    .ToListAsync(cancellationToken);
                var last = open.OrderByDescending(c => c.SentOn).FirstOrDefault();
                if (last != null && last.SentOn.AddSeconds(otp.ResendSecondsOrDefault) > now)
                {
                    var wait = (int)Math.Ceiling((last.SentOn.AddSeconds(otp.ResendSecondsOrDefault) - now).TotalSeconds);
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"A code was just sent{(last.SentTo == null ? string.Empty : " to " + last.SentTo)}. You can ask for a new one in {wait} seconds.");
                }

                var user = await _people.GetAsync(actor.UserId, cancellationToken);
                var challenge = new utblWfOtpChallenge
                {
                    Id = Guid.NewGuid(),
                    TaskId = task.Id,
                    ActionKey = action.Key,
                    UserId = actor.UserId,
                    Channel = provider.Key,
                    SentOn = now,
                    ExpiresOn = now.AddMinutes(otp.ValidMinutesOrDefault),
                    MaxAttempts = otp.MaxAttemptsOrDefault
                };
                var code = provider.VerifiesOwnCodes ? null : NewOtpCode(otp.LengthOrDefault, otp.CharactersOrDefault);
                var sent = await provider.SendAsync(new WorkflowOtpMessage
                {
                    UserId = actor.UserId,
                    UserName = string.IsNullOrWhiteSpace(user?.DisplayName) ? actor.DisplayName : user.DisplayName,
                    Email = user?.Email,
                    Code = code,
                    CodeLength = otp.LengthOrDefault,
                    Characters = otp.CharactersOrDefault,
                    ValidMinutes = otp.ValidMinutesOrDefault,
                    Text = OtpText(otp, code, action.Label, run.Instance.SubjectNumber ?? run.Instance.SubjectId, node.Name),
                    IsDefaultText = string.IsNullOrWhiteSpace(otp.Message),
                    TemplateId = string.IsNullOrWhiteSpace(otp.TemplateId) ? null : otp.TemplateId.Trim(),
                    ActionLabel = action.Label,
                    SubjectId = run.Instance.SubjectId,
                    SubjectNumber = run.Instance.SubjectNumber,
                    StepName = node.Name
                }, cancellationToken);
                if (!sent.Sent)
                    throw new WorkflowException(WorkflowErrorCode.Validation, sent.Error ?? "The one-time code could not be sent. Try again.");

                // A new code replaces the ones sent before
                foreach (var older in open)
                    older.UsedOn = now;
                challenge.CodeHash = code == null ? null : OtpHash(challenge.Id, code);
                challenge.ProviderReference = sent.Reference;
                challenge.SentTo = sent.SentTo;
                _db.utblWfOtpChallenges.Add(challenge);
                await _db.SaveChangesAsync(cancellationToken);

                return new OtpChallengeDto
                {
                    ChallengeId = challenge.Id,
                    SentTo = challenge.SentTo,
                    ExpiresOn = challenge.ExpiresOn,
                    ResendAfter = now.AddSeconds(otp.ResendSecondsOrDefault),
                    Length = otp.LengthOrDefault,
                    Characters = otp.CharactersOrDefault
                };
            });

        /// <summary>
        /// The code entered for the action: null when right (the code is used up with the action), otherwise why not
        /// and, for a wrong code, the challenge whose try is counted.
        /// </summary>
        private async Task<(string? Problem, Guid? WrongChallenge)> CheckOtpAsync(utblWfTask task, ActionDefinition action, WorkflowActor actor, string? entered, CancellationToken cancellationToken)
        {
            var code = NormalizeOtp(entered);
            if (code.Length == 0)
                return ("Enter the one-time code sent to you.", null);
            if (string.IsNullOrEmpty(actor.UserId))
                return ("Sign in to take this action.", null);

            var challenge = await _db.utblWfOtpChallenges
                .Where(c => c.TaskId == task.Id && c.ActionKey == action.Key && c.UserId == actor.UserId && c.UsedOn == null)
                .OrderByDescending(c => c.SentOn)
                .FirstOrDefaultAsync(cancellationToken);
            if (challenge == null)
                return ("Send yourself a one-time code first, then enter it.", null);
            if (challenge.ExpiresOn <= DateTime.UtcNow)
                return ("The one-time code has expired. Send a new one.", null);
            if (challenge.Attempts >= challenge.MaxAttempts)
                return ("Too many wrong tries. Send a new code.", null);

            bool right;
            if (challenge.CodeHash != null)
                right = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(OtpHash(challenge.Id, code)), Encoding.ASCII.GetBytes(challenge.CodeHash));
            else
            {
                var provider = _otpProviders.FirstOrDefault(p => string.Equals(p.Key, challenge.Channel, StringComparison.OrdinalIgnoreCase))
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"The provider '{challenge.Channel}' that sent the code is no longer set up.");
                right = await provider.VerifyAsync(new WorkflowOtpCheck
                {
                    UserId = actor.UserId,
                    Code = code,
                    Reference = challenge.ProviderReference,
                    SentTo = challenge.SentTo
                }, cancellationToken);
            }

            if (!right)
            {
                var left = challenge.MaxAttempts - challenge.Attempts - 1;
                return (left > 0
                    ? $"The one-time code is not right. {left} {(left == 1 ? "try" : "tries")} left."
                    : "The one-time code is not right. Send a new code.", challenge.Id);
            }

            challenge.UsedOn = DateTime.UtcNow; // saved with the action
            return (null, null);
        }

        /// <summary>The button's provider, or the first one when it names none.</summary>
        private IWorkflowOtpProvider? OtpProvider(string? channel) =>
            string.IsNullOrWhiteSpace(channel)
                ? _otpProviders.FirstOrDefault()
                : _otpProviders.FirstOrDefault(p => string.Equals(p.Key, channel.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>A random code of the length (4 to 10) from the set's alphabet (OtpCharacterSets).</summary>
        public static string NewOtpCode(int length, string characters)
        {
            var alphabet = OtpCharacterSets.Alphabet(characters);
            var chars = new char[Math.Clamp(length, 4, 10)];
            for (var i = 0; i < chars.Length; i++)
                chars[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            return new string(chars);
        }

        /// <summary>Spaces and dashes ignored, letters in capitals (codes avoid look-alike letters).</summary>
        internal static string NormalizeOtp(string? code) =>
            new string((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();

        internal static string OtpHash(Guid challengeId, string code) =>
            Convert.ToHexString(HMACSHA256.HashData(challengeId.ToByteArray(), Encoding.UTF8.GetBytes(NormalizeOtp(code))));

        internal static string OtpText(ActionOtpParams otp, string? code, string actionLabel, string number, string? step) =>
            (string.IsNullOrWhiteSpace(otp.Message) ? ActionOtpParams.DefaultMessage : otp.Message)
                .Replace("{code}", code ?? "{code}", StringComparison.OrdinalIgnoreCase)
                .Replace("{minutes}", otp.ValidMinutesOrDefault.ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{action}", actionLabel, StringComparison.OrdinalIgnoreCase)
                .Replace("{number}", number, StringComparison.OrdinalIgnoreCase)
                .Replace("{step}", step ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }
}
