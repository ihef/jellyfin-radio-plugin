# A stand-in Sonos (UPnP media renderer) for checking how Jellyfin's DLNA Play To handles pause and
# resume of an endless stream. It plays by reading the stream over HTTP and stops reading on Pause.
# Resume modes: "range" carries on, reopening the stream with a Range header if it was closed;
# "giveup" stops 2 s after Play, which is what a real Sonos S1 seems to do with a live stream.
# Add "drop" to close the stream on Pause, "paced" to read at a steady pace (so a library song lasts),
# "sameid" to report the same track id for every stream, as a speaker that swaps in its own track details would.
# Usage: fakesonos.py <ip> <port> <range|giveup> [drop] [paced] [sameid]   (Jellyfin's LAN subnets must include <ip>)
import http.server, socket, socketserver, struct, sys, threading, time, urllib.request, re, html

IP, PORT, MODE = sys.argv[1], int(sys.argv[2]), sys.argv[3]
DROP = 'drop' in sys.argv[4:]  # close the stream on Pause, like a renderer that lets go of a live stream
PACED = 'paced' in sys.argv[4:]
SAMEID = 'sameid' in sys.argv[4:]
SAMEID_META = ('<DIDL-Lite xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:upnp="urn:schemas-upnp-org:metadata-1-0/upnp/" '
               'xmlns="urn:schemas-upnp-org:metadata-1-0/DIDL-Lite/"><item id="-1" parentID="-1" restricted="true">'
               '<dc:title>stream</dc:title><upnp:class>object.item</upnp:class></item></DIDL-Lite>')
UUID = 'RINCON_FAKE000000001400'
UA = 'Linux UPnP/1.0 Sonos/63.2-89270 (ZPS9)'
T0 = time.time()

def log(*a):
    print('%7.2f' % (time.time() - T0), *a, flush=True)

DESC = f'''<?xml version="1.0"?>
<root xmlns="urn:schemas-upnp-org:device-1-0"><specVersion><major>1</major><minor>0</minor></specVersion>
<device><deviceType>urn:schemas-upnp-org:device:MediaRenderer:1</deviceType>
<friendlyName>Fake Sonos</friendlyName><manufacturer>Sonos, Inc.</manufacturer><manufacturerURL>http://www.sonos.com</manufacturerURL>
<modelNumber>S1</modelNumber><modelName>Sonos One</modelName><roomName>Kitchen</roomName><UDN>uuid:{UUID}</UDN>
<serviceList>
<service><serviceType>urn:schemas-upnp-org:service:AVTransport:1</serviceType><serviceId>urn:upnp-org:serviceId:AVTransport</serviceId><SCPDURL>/avt.xml</SCPDURL><controlURL>/avt</controlURL><eventSubURL>/avt/ev</eventSubURL></service>
<service><serviceType>urn:schemas-upnp-org:service:RenderingControl:1</serviceType><serviceId>urn:upnp-org:serviceId:RenderingControl</serviceId><SCPDURL>/rc.xml</SCPDURL><controlURL>/rc</controlURL><eventSubURL>/rc/ev</eventSubURL></service>
<service><serviceType>urn:schemas-upnp-org:service:ConnectionManager:1</serviceType><serviceId>urn:upnp-org:serviceId:ConnectionManager</serviceId><SCPDURL>/cm.xml</SCPDURL><controlURL>/cm</controlURL><eventSubURL>/cm/ev</eventSubURL></service>
</serviceList></device></root>'''

def scpd(actions, vars_):
    a = ''.join('<action><name>%s</name><argumentList>%s</argumentList></action>' % (n, ''.join(
        '<argument><name>%s</name><direction>%s</direction><relatedStateVariable>%s</relatedStateVariable></argument>' % x for x in args))
        for n, args in actions)
    v = ''.join('<stateVariable sendEvents="no"><name>%s</name><dataType>%s</dataType>%s</stateVariable>' % (n, t,
        ('<allowedValueList>%s</allowedValueList>' % ''.join('<allowedValue>%s</allowedValue>' % x for x in al)) if al else '')
        for n, t, al in vars_)
    return '<?xml version="1.0"?><scpd xmlns="urn:schemas-upnp-org:service-1-0"><specVersion><major>1</major><minor>0</minor></specVersion><actionList>%s</actionList><serviceStateTable>%s</serviceStateTable></scpd>' % (a, v)

I = ('InstanceID', 'in', 'A_ARG_TYPE_InstanceID')
AVT = scpd([
    ('SetAVTransportURI', [I, ('CurrentURI', 'in', 'AVTransportURI'), ('CurrentURIMetaData', 'in', 'AVTransportURIMetaData')]),
    ('SetNextAVTransportURI', [I, ('NextURI', 'in', 'NextAVTransportURI'), ('NextURIMetaData', 'in', 'NextAVTransportURIMetaData')]),
    ('Play', [I, ('Speed', 'in', 'TransportPlaySpeed')]),
    ('Pause', [I]), ('Stop', [I]),
    ('Seek', [I, ('Unit', 'in', 'A_ARG_TYPE_SeekMode'), ('Target', 'in', 'A_ARG_TYPE_SeekTarget')]),
    ('GetTransportInfo', [I, ('CurrentTransportState', 'out', 'TransportState')]),
    ('GetPositionInfo', [I, ('TrackURI', 'out', 'CurrentTrackURI')]),
    ('GetMediaInfo', [I, ('CurrentURI', 'out', 'AVTransportURI')]),
], [('A_ARG_TYPE_InstanceID', 'ui4', None), ('AVTransportURI', 'string', None), ('AVTransportURIMetaData', 'string', None),
    ('NextAVTransportURI', 'string', None), ('NextAVTransportURIMetaData', 'string', None),
    ('TransportPlaySpeed', 'string', ['1']), ('A_ARG_TYPE_SeekMode', 'string', ['REL_TIME', 'TRACK_NR']),
    ('A_ARG_TYPE_SeekTarget', 'string', None), ('TransportState', 'string', None), ('CurrentTrackURI', 'string', None)])
RC = scpd([('GetVolume', [I, ('Channel', 'in', 'A_ARG_TYPE_Channel'), ('CurrentVolume', 'out', 'Volume')]),
           ('SetVolume', [I, ('Channel', 'in', 'A_ARG_TYPE_Channel'), ('DesiredVolume', 'in', 'Volume')]),
           ('GetMute', [I, ('Channel', 'in', 'A_ARG_TYPE_Channel'), ('CurrentMute', 'out', 'Mute')]),
           ('SetMute', [I, ('Channel', 'in', 'A_ARG_TYPE_Channel'), ('DesiredMute', 'in', 'Mute')])],
          [('A_ARG_TYPE_InstanceID', 'ui4', None), ('A_ARG_TYPE_Channel', 'string', ['Master']), ('Volume', 'ui2', None), ('Mute', 'boolean', None)])
CM = scpd([('GetProtocolInfo', [('Source', 'out', 'SourceProtocolInfo'), ('Sink', 'out', 'SinkProtocolInfo')])],
          [('SourceProtocolInfo', 'string', None), ('SinkProtocolInfo', 'string', None)])

# ---- player state ----
lock = threading.Lock()
st = {'state': 'STOPPED', 'uri': '', 'meta': '', 'conn': None, 'bytes': 0, 'reading': False, 'gen': 0, 'started': 0.0}


def open_stream(uri, start):
    req = urllib.request.Request(uri, headers={'User-Agent': UA, 'Icy-MetaData': '1'})
    if start and MODE == 'range':
        req.add_header('Range', 'bytes=%d-' % start)
    log('HTTP GET', re.sub(r'^https?://[^/]+', '', uri)[:90], '(Range: bytes=%d-)' % start if start and MODE == 'range' else '')
    try:
        r = urllib.request.urlopen(req, timeout=30)
    except Exception as e:
        log('  stream request failed:', e)
        return None
    log('  answer', r.status, 'Content-Type', r.headers.get('Content-Type'), 'Content-Range', r.headers.get('Content-Range'),
        'Content-Length', r.headers.get('Content-Length'), 'after %.1fs' % (time.time() - T0 - 0))
    return r


def reader(gen):
    # reads while 'reading' is set; on a closed connection while playing, reconnects once like a renderer resuming
    first = True
    while True:
        with lock:
            if st['gen'] != gen:
                return
            reading, conn = st['reading'], st['conn']
        if not reading:
            time.sleep(0.1)
            continue
        if conn is None:
            t = time.time()
            conn = open_stream(st['uri'], st['bytes'])
            with lock:
                if st['gen'] != gen:
                    return
                if conn is None:
                    st['state'] = 'STOPPED'
                    st['reading'] = False
                    log('  -> state STOPPED (could not open stream)')
                    continue
                st['conn'] = conn
        try:
            t = time.time()
            b = conn.read(4096)
        except Exception as e:
            b = b''
            log('  read error', type(e).__name__, e)
        if not b:
            log('  connection ended after', st['bytes'], 'bytes')
            with lock:
                st['conn'] = None
                if st.get('resumed_once'):
                    st['state'] = 'STOPPED'; st['reading'] = False
                    log('  -> state STOPPED (stream ended again)')
                    continue
                st['resumed_once'] = True
            continue
        with lock:
            if first:
                log('  first audio bytes after %.1fs of asking' % (time.time() - st['started']))
                first = False
            st['bytes'] += len(b)
            if st['state'] == 'TRANSITIONING':
                st['state'] = 'PLAYING'
        if PACED:
            time.sleep(0.05)


def soap(body):
    m = re.search(r'<(?:\w+:)?(\w+) xmlns:\w+="urn:schemas-upnp-org:service:(\w+):1"', body)
    action = m.group(1) if m else '?'
    def arg(n):
        mm = re.search(r'<%s[^>]*>(.*?)</%s>' % (n, n), body, re.S)
        return html.unescape(mm.group(1)) if mm else ''
    out = ''
    with lock:
        if action == 'SetAVTransportURI':
            st['gen'] += 1
            if st['conn']:
                try: st['conn'].close()
                except Exception: pass
            st.update(uri=arg('CurrentURI'), meta=arg('CurrentURIMetaData'), conn=None, bytes=0, reading=False, state='STOPPED', resumed_once=False)
            log('SOAP SetAVTransportURI', re.sub(r'^https?://[^/]+', '', st['uri']))
            threading.Thread(target=reader, args=(st['gen'],), daemon=True).start()
        elif action == 'Play':
            log('SOAP Play (state was %s)' % st['state'])
            if st['state'] == 'PAUSED_PLAYBACK' and MODE == 'giveup':
                # what the real Sonos seems to do with a live stream: it can't carry on, so it stops
                def give_up(g=st['gen']):
                    time.sleep(2)
                    with lock:
                        if st['gen'] == g:
                            st['state'] = 'STOPPED'; st['reading'] = False
                            if st['conn']:
                                try: st['conn'].close()
                                except Exception: pass
                            st['conn'] = None
                            log('  gave up resuming -> state STOPPED')
                threading.Thread(target=give_up, daemon=True).start()
            elif st['state'] == 'PAUSED_PLAYBACK':
                st['state'] = 'PLAYING'
                st['reading'] = True
                st['resumed_once'] = False
            elif st['state'] == 'STOPPED' and st['uri']:
                st['state'] = 'TRANSITIONING'; st['reading'] = True; st['started'] = time.time()
        elif action == 'Pause':
            log('SOAP Pause, total bytes so far', st['bytes'])
            st['state'] = 'PAUSED_PLAYBACK'; st['reading'] = False
            if DROP and st['conn']:
                try: st['conn'].close()
                except Exception: pass
                st['conn'] = None
                log('  closed the stream connection')
        elif action == 'Stop':
            log('SOAP Stop')
            st['state'] = 'STOPPED'; st['reading'] = False
            if st['conn']:
                try: st['conn'].close()
                except Exception: pass
            st['conn'] = None
        elif action == 'GetTransportInfo':
            out = '<CurrentTransportState>%s</CurrentTransportState><CurrentTransportStatus>OK</CurrentTransportStatus><CurrentSpeed>1</CurrentSpeed>' % st['state']
        elif action == 'GetPositionInfo':
            tm = '' if st['state'] == 'STOPPED' else html.escape(SAMEID_META if SAMEID else st['meta'])
            out = '<Track>1</Track><TrackDuration>0:00:00</TrackDuration><TrackMetaData>%s</TrackMetaData><TrackURI>%s</TrackURI><RelTime>0:00:%02d</RelTime><AbsTime>NOT_IMPLEMENTED</AbsTime>' % (
                tm, html.escape(st['uri']) if st['state'] != 'STOPPED' else '', min(59, st['bytes'] // 16000))
        elif action == 'GetMediaInfo':
            out = '<NrTracks>1</NrTracks><CurrentURI>%s</CurrentURI><CurrentURIMetaData>%s</CurrentURIMetaData>' % (html.escape(st['uri']), html.escape(st['meta']))
        elif action == 'GetVolume':
            out = '<CurrentVolume>20</CurrentVolume>'
        elif action == 'GetMute':
            out = '<CurrentMute>0</CurrentMute>'
        elif action == 'GetProtocolInfo':
            out = '<Source></Source><Sink>http-get:*:audio/mpeg:*,http-get:*:audio/mp4:*,http-get:*:audio/aac:*,http-get:*:audio/flac:*,http-get:*:audio/x-flac:*</Sink>'
        elif action not in ('SetNextAVTransportURI', 'SetVolume', 'SetMute', 'Seek'):
            log('SOAP', action)
        if action in ('SetNextAVTransportURI', 'Seek'):
            log('SOAP', action, arg('NextURI')[:80] or arg('Target'))
    ns = re.search(r'urn:schemas-upnp-org:service:\w+:1', body).group(0)
    return '<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/"><s:Body><u:%sResponse xmlns:u="%s">%s</u:%sResponse></s:Body></s:Envelope>' % (action, ns, out, action)


class H(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'
    def send(self, code, body, ctype='text/xml; charset="utf-8"'):
        b = body.encode()
        self.send_response(code); self.send_header('Content-Type', ctype); self.send_header('Content-Length', str(len(b)))
        self.send_header('Server', UA); self.end_headers(); self.wfile.write(b)
    def do_GET(self):
        self.send(200, {'/desc.xml': DESC, '/avt.xml': AVT, '/rc.xml': RC, '/cm.xml': CM}.get(self.path, ''))
    def do_POST(self):
        body = self.rfile.read(int(self.headers.get('Content-Length', 0))).decode()
        self.send(200, soap(body))
    def do_SUBSCRIBE(self):
        self.send_response(200); self.send_header('SID', 'uuid:sub-1'); self.send_header('TIMEOUT', 'Second-1800'); self.send_header('Content-Length', '0'); self.end_headers()
    do_UNSUBSCRIBE = do_SUBSCRIBE
    def log_message(self, *a): pass


class S(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True


def ssdp():
    loc = 'http://%s:%d/desc.xml' % (IP, PORT)
    nt = 'urn:schemas-upnp-org:device:MediaRenderer:1'
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM, socket.IPPROTO_UDP)
    s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    s.bind(('', 1900))
    s.setsockopt(socket.IPPROTO_IP, socket.IP_ADD_MEMBERSHIP, socket.inet_aton('239.255.255.250') + socket.inet_aton(IP))
    s.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_IF, socket.inet_aton(IP))
    s.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_LOOP, 1)
    def notify():
        while True:
            msg = ('NOTIFY * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nCACHE-CONTROL: max-age=1800\r\nLOCATION: %s\r\nNT: %s\r\nNTS: ssdp:alive\r\nSERVER: %s\r\nUSN: uuid:%s::%s\r\n\r\n' % (loc, nt, UA, UUID, nt))
            s.sendto(msg.encode(), ('239.255.255.250', 1900))
            time.sleep(5)
    threading.Thread(target=notify, daemon=True).start()
    while True:
        data, addr = s.recvfrom(4096)
        if data.startswith(b'M-SEARCH'):
            msg = ('HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=1800\r\nEXT:\r\nLOCATION: %s\r\nSERVER: %s\r\nST: %s\r\nUSN: uuid:%s::%s\r\n\r\n' % (loc, UA, nt, UUID, nt))
            s.sendto(msg.encode(), addr)


threading.Thread(target=ssdp, daemon=True).start()
log('fake renderer at http://%s:%d/desc.xml, resume mode %s' % (IP, PORT, MODE))
S((IP, PORT), H).serve_forever()
