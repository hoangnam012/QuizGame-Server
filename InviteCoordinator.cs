using System;
using System.Collections.Generic;

namespace GameServer
{
    public sealed class PendingInvite
    {
        public string Sender { get; }
        public string Receiver { get; }
        public DateTime CreatedAt { get; }

        public PendingInvite(string sender, string receiver)
        {
            Sender = sender;
            Receiver = receiver;
            CreatedAt = DateTime.UtcNow;
        }
    }

    public sealed class InviteCoordinator
    {
        private readonly Dictionary<string, PendingInvite> _pendingInvites = new(StringComparer.OrdinalIgnoreCase);
        private readonly TimeSpan _inviteLifetime = TimeSpan.FromMinutes(2);

        public bool TryCreate(string sender, string receiver, out string error)
        {
            CleanupExpired();
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(sender) || string.IsNullOrWhiteSpace(receiver))
            {
                error = "INVALID_USER";
                return false;
            }

            if (sender.Equals(receiver, StringComparison.OrdinalIgnoreCase))
            {
                error = "SELF_INVITE";
                return false;
            }

            string key = BuildKey(sender, receiver);
            if (_pendingInvites.ContainsKey(key))
            {
                error = "INVITE_ALREADY_SENT";
                return false;
            }

            _pendingInvites[key] = new PendingInvite(sender, receiver);
            return true;
        }

        public bool TryAccept(string receiver, string sender, out PendingInvite invite, out string error)
        {
            CleanupExpired();
            error = string.Empty;
            string key = BuildKey(sender, receiver);

            if (!_pendingInvites.Remove(key, out invite!))
            {
                error = "INVITE_NOT_FOUND";
                return false;
            }

            return true;
        }

        public bool TryReject(string receiver, string sender, out string error)
        {
            CleanupExpired();
            error = string.Empty;
            if (!_pendingInvites.Remove(BuildKey(sender, receiver)))
            {
                error = "INVITE_NOT_FOUND";
                return false;
            }

            return true;
        }

        private void CleanupExpired()
        {
            DateTime threshold = DateTime.UtcNow - _inviteLifetime;
            List<string> expiredKeys = new();

            foreach (var pair in _pendingInvites)
            {
                if (pair.Value.CreatedAt < threshold)
                {
                    expiredKeys.Add(pair.Key);
                }
            }

            foreach (string key in expiredKeys)
            {
                _pendingInvites.Remove(key);
            }
        }

        private static string BuildKey(string sender, string receiver)
        {
            return $"{sender.Trim()}\n{receiver.Trim()}";
        }
    }
}
