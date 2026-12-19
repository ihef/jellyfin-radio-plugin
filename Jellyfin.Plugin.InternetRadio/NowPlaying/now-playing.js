/*
 * Internet Radio, Now playing (D24): shows the current song of an Internet Radio station in the
 * Jellyfin web player (now-playing bar, full-screen player, and the browser's or phone's media
 * controls).
 *
 * The web player shows the station's name and never asks again. This script finds the web
 * client's playback manager by wrapping window.Events.trigger, asks the plugin for the song
 * every 15 seconds while a station plays on this device, writes the song into the web client's
 * own copy of the item (Name, Artists, Album), and asks the player screens to redraw.
 * Nothing is sent back to the server.
 *
 * Cast player resync: while this device controls another one (casting, for example to a Sonos
 * over DLNA), the web client's remote player shows the last update the server sent over the live
 * connection. If that connection dies without closing, as it can when an iPad app is paused in
 * the background, the player keeps an old item and pause state. So every 10 seconds while
 * casting, and when the app comes back to the front, this script asks the server what the other
 * device plays. If the player shows something else and no newer update came meanwhile, it gives
 * the player the server's answer and, when the live connection has gone quiet, reopens it.
 */
(function () {
    'use strict';

    var POLL_MS = 15000;
    var SYNC_MS = 10000;
    var LOG = '[InternetRadioNowPlaying]';
    var pm = null;
    var current = null;
    var timer = null;
    var originalTrigger = null;
    var syncTimer = null;
    var syncBusy = false;
    var lastSeen = null;

    function hook() {
        var events = window.Events;
        if (!events || typeof events.trigger !== 'function') {
            setTimeout(hook, 300);
            return;
        }

        if (events.__internetRadioNowPlaying) {
            return;
        }

        events.__internetRadioNowPlaying = true;
        originalTrigger = events.trigger;
        events.trigger = function (obj, type) {
            var result = originalTrigger.apply(this, arguments);
            try {
                if (obj && typeof obj.currentItem === 'function' && typeof obj.getPlayerState === 'function'
                    && typeof obj.getCurrentPlayer === 'function') {
                    pm = obj;
                    if (type === 'playbackstart' || type === 'playbackstop' || type === 'playerchange') {
                        setTimeout(check, 0);
                    }
                }
            } catch (e) {
                console.warn(LOG, e);
            }

            return result;
        };
        console.info(LOG, 'ready');
    }

    function check() {
        watchCast();
        var player = pm && pm.getCurrentPlayer();
        var item = player && player.isLocalPlayer ? pm.currentItem(player) : null;
        if (!item || !item.ChannelId || item.MediaType !== 'Audio') {
            stop();
            return;
        }

        if (current && current.item === item) {
            return;
        }

        stop();
        current = {
            item: item,
            player: player,
            original: {
                Name: item.Name,
                Artists: item.Artists,
                ArtistItems: item.ArtistItems,
                Album: item.Album
            },
            shown: null
        };
        poll();
        timer = setInterval(poll, POLL_MS);
    }

    function stop() {
        if (timer) {
            clearInterval(timer);
            timer = null;
        }

        if (current) {
            restore(current);
            current = null;
        }
    }

    function poll() {
        var watching = current;
        if (!watching || !window.ApiClient) {
            return;
        }

        var url = window.ApiClient.getUrl('InternetRadio/NowPlaying/Current', { itemId: watching.item.Id });
        window.ApiClient.getJSON(url).then(function (answer) {
            if (current !== watching) {
                return;
            }

            if (!answer || !answer.IsStation) {
                // Another channel's item: leave it alone.
                clearInterval(timer);
                timer = null;
                current = null;
                return;
            }

            show(watching, answer.Song);
        }, function (e) {
            console.debug(LOG, 'song request failed', e);
        });
    }

    function show(watching, song) {
        var item = watching.item;
        var station = watching.original.Name;
        var line1 = null;
        var line2 = null;
        if (song && song.Title) {
            line1 = song.Title;
            line2 = song.Artist ? song.Artist + ' · ' + station : station;
        } else if (song && song.Show) {
            line1 = song.Show;
            line2 = station;
        }

        var key = line1 + '|' + line2;
        if (key === watching.shown) {
            return;
        }

        watching.shown = key;
        if (line1) {
            item.Name = line1;
            item.Artists = [line2];
            item.ArtistItems = [];
            item.Album = song.Album || station;
        } else {
            item.Name = watching.original.Name;
            item.Artists = watching.original.Artists;
            item.ArtistItems = watching.original.ArtistItems;
            item.Album = watching.original.Album;
        }

        redraw(watching.player);
    }

    function restore(watching) {
        var item = watching.item;
        var o = watching.original;
        item.Name = o.Name;
        item.Artists = o.Artists;
        item.ArtistItems = o.ArtistItems;
        item.Album = o.Album;
    }

    function redraw(player) {
        try {
            if (pm && player && originalTrigger && pm.getCurrentPlayer() === player) {
                originalTrigger.call(window.Events, player, 'statechange', [pm.getPlayerState(player)]);
            }
        } catch (e) {
            console.warn(LOG, 'redraw failed', e);
        }
    }

    function castPlayer() {
        var player = pm && pm.getCurrentPlayer();
        return player && !player.isLocalPlayer && player.id === 'remoteplayer' ? player : null;
    }

    function watchCast() {
        if (castPlayer()) {
            if (!syncTimer) {
                lastSeen = null;
                syncTimer = setInterval(function () {
                    syncCast(false);
                }, SYNC_MS);
            }
        } else if (syncTimer) {
            clearInterval(syncTimer);
            syncTimer = null;
            lastSeen = null;
        }
    }

    function shownKey(state) {
        var item = state && state.NowPlayingItem;
        var playState = (state && state.PlayState) || {};
        return (item ? item.Id + '|' + item.Name : '') + '|' + !!playState.IsPaused;
    }

    function syncCast(resumed) {
        var player = castPlayer();
        var api = window.ApiClient;
        if (!player || !api || syncBusy || typeof api.getSessions !== 'function'
            || (typeof document !== 'undefined' && document.visibilityState === 'hidden')) {
            return;
        }

        var info = pm.getPlayerInfo ? pm.getPlayerInfo() : null;
        var targetId = info && info.id;
        if (!targetId) {
            return;
        }

        var before = player.lastPlayerData;
        syncBusy = true;
        api.getSessions({ ControllableByUserId: api.getCurrentUserId() }).then(function (sessions) {
            syncBusy = false;
            if (castPlayer() !== player) {
                return;
            }

            var shown = player.lastPlayerData;
            // No update from the server since the last look: the live connection may have died.
            var quiet = shown === lastSeen;
            lastSeen = shown;
            if (shown !== before) {
                // An update came over the live connection while asking: it is the newer one.
                return;
            }

            var fresh = (sessions || []).filter(function (s) {
                return s.Id === targetId;
            })[0];
            if (!fresh || shownKey(fresh) === shownKey(shown)) {
                return;
            }

            console.info(LOG, 'the cast player was behind the server; updating it');
            if (fresh.NowPlayingItem) {
                var item = fresh.NowPlayingItem;
                item.ServerId = item.ServerId || api.serverId();
                if (!item.ImageTags || (!item.ImageTags.Primary && item.PrimaryImageTag)) {
                    item.ImageTags = item.ImageTags || {};
                    item.ImageTags.Primary = item.PrimaryImageTag;
                }
            }

            var wasPaused = !!(shown && shown.PlayState && shown.PlayState.IsPaused);
            var isPaused = !!(fresh.PlayState && fresh.PlayState.IsPaused);
            player.lastPlayerData = fresh;
            lastSeen = fresh;
            originalTrigger.call(window.Events, player, 'statechange', [fresh]);
            if (wasPaused !== isPaused) {
                originalTrigger.call(window.Events, player, isPaused ? 'pause' : 'unpause', [fresh]);
            }

            if (quiet || resumed) {
                reconnect(api);
            }
        }, function (e) {
            syncBusy = false;
            console.debug(LOG, 'session check failed', e);
        });
    }

    function reconnect(api) {
        // The client library opens a new connection, with the same subscriptions, when its socket closes.
        var socket = api._sdk && api._sdk.webSocket && api._sdk.webSocket.socket;
        if (socket && typeof socket.close === 'function') {
            console.info(LOG, 'reopening the live connection to the server');
            try {
                socket.close();
            } catch (e) {
                console.debug(LOG, 'could not close the live connection', e);
            }
        }
    }

    function onFront() {
        if (typeof document !== 'undefined' && document.visibilityState === 'hidden') {
            return;
        }

        setTimeout(function () {
            syncCast(true);
        }, 500);
    }

    if (typeof document !== 'undefined' && document.addEventListener) {
        document.addEventListener('visibilitychange', onFront);
        window.addEventListener('pageshow', onFront);
    }

    hook();
})();
