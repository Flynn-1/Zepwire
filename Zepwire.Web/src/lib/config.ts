export const ICE_SERVERS: RTCIceServer[] = import.meta.env.VITE_ICE_SERVERS
  ? JSON.parse(import.meta.env.VITE_ICE_SERVERS)
  : [
      { urls: 'stun:stun.l.google.com:19302' }
    ];
