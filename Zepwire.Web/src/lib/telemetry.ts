export function getOnlineStatus(lastSeen: string | null | undefined): 'Online' | 'Offline' {
  if (!lastSeen) return 'Offline';

  const lastSeenDate = new Date(lastSeen);
  const now = new Date();

  // Heartbeat threshold: 2 minutes (120,000 milliseconds)
  const diffInMinutes = (now.getTime() - lastSeenDate.getTime()) / (1000 * 60);

  return diffInMinutes < 2 ? 'Online' : 'Offline';
}
