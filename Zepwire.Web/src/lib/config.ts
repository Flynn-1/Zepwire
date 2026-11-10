export const ICE_SERVERS = import.meta.env.VITE_ICE_SERVERS
  ? JSON.parse(import.meta.env.VITE_ICE_SERVERS)
  : [
      { urls: 'stun:stun.l.google.com:19302' },
      {
        urls: 'turn:openrelay.metered.ca:80',
        username: 'openrelayproject',
        credential: 'openrelayproject'
      },
      {
        urls: 'turn:openrelay.metered.ca:443',
        username: 'openrelayproject',
        credential: 'openrelayproject'
      }
    ];
