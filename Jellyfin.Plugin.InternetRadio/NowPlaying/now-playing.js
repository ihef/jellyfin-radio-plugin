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
 */
(function () {
    'use strict';

    var POLL_MS = 15000;
    var LOG = '[InternetRadioNowPlaying]';
    var pm = null;
    var current = null;
    var timer = null;
    var originalTrigger = null;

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

    hook();
})();
