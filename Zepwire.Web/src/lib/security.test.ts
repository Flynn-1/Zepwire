import { describe, it, expect } from 'vitest';
import { sanitizeCsvCell, buildCsvDocument } from './csv';
import {
  isSafeHttpUrl,
  isTrustedSameOrigin,
  moveSecretParamsToFragment,
  parseViewerParams,
} from './urlSecurity';
import { sanitizeDownloadFileName } from './viewer-engine/FileTransferService';

describe('Web security helpers', () => {
  it('neutralizes CSV formula injection triggers', () => {
    expect(sanitizeCsvCell('=CMD("calc")')).toBe('"\'=CMD(""calc"")"');
    expect(sanitizeCsvCell('+1+1')).toBe('"\'+1+1"');
    expect(sanitizeCsvCell('-2+3')).toBe('"\'-2+3"');
    expect(sanitizeCsvCell('@SUM(A1)')).toBe('"\'@SUM(A1)"');
    expect(sanitizeCsvCell('\t1+1')).toBe('"\'\t1+1"');
    expect(sanitizeCsvCell('NormalHost')).toBe('"NormalHost"');
    expect(buildCsvDocument(['Host', 'Cmd'], [['pc1', '=1+1']])).toBe('"Host","Cmd"\n"pc1","\'=1+1"');
  });

  it('rejects javascript:, data:, and cross-origin URLs', () => {
    expect(isSafeHttpUrl('https://zepwire.example/join?token=abc')).toBe(true);
    expect(isSafeHttpUrl('/Viewer?sessionId=1')).toBe(true);
    expect(isSafeHttpUrl('javascript:alert(1)')).toBe(false);
    expect(isSafeHttpUrl('data:text/html,<script>alert(1)</script>')).toBe(false);

    expect(isTrustedSameOrigin('https://rmm.example.com/Viewer?s=1', 'https://rmm.example.com')).toBe(true);
    expect(isTrustedSameOrigin('https://rmm.example.com.attacker.tld/Viewer', 'https://rmm.example.com')).toBe(false);
    expect(isTrustedSameOrigin('null', 'https://rmm.example.com')).toBe(false);
    expect(isTrustedSameOrigin('data:text/html,hi', 'https://rmm.example.com')).toBe(false);
  });

  it('moves accessKey and otp parameters from query string into URL fragment and parses both', () => {
    const rewritten = moveSecretParamsToFragment(
      'https://rmm.example.com/Viewer?mode=Unattended&sessionId=abc&accessKey=secret123&otp=999',
      'https://rmm.example.com'
    );
    expect(rewritten).toBe('https://rmm.example.com/Viewer?mode=Unattended&sessionId=abc#accessKey=secret123&otp=999');

    const parsed = parseViewerParams('?mode=Unattended&sessionId=abc', '#accessKey=secret123&otp=999');
    expect(parsed.mode).toBe('Unattended');
    expect(parsed.sessionId).toBe('abc');
    expect(parsed.accessKey).toBe('secret123');
    expect(parsed.otp).toBe('999');
  });

  it('sanitizes remote file download names against path traversal', () => {
    expect(sanitizeDownloadFileName('../../etc/passwd')).toBe('passwd');
    expect(sanitizeDownloadFileName('..\\..\\Windows\\System32\\cmd.exe')).toBe('cmd.exe');
    expect(sanitizeDownloadFileName('   ...  ')).toBe('downloaded_file');
  });
});
