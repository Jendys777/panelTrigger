using System;
using System.Collections.Generic;

namespace SnowblindMusic
{
    public class TrackState
    {
        public bool Connected { get; set; }
        public bool HasTab { get; set; }
        public bool IsPlaying { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string ArtworkUrl { get; set; }
        public double CurrentTime { get; set; }
        public double Duration { get; set; }
        public int Volume { get; set; }
        public bool IsMuted { get; set; }
        public bool IsLiked { get; set; }
        public string VideoId { get; set; }
        public string PlaylistId { get; set; }

        public TrackState()
        {
            Title = "";
            Artist = "";
            Album = "";
            ArtworkUrl = "";
            Volume = 100;
            VideoId = "";
            PlaylistId = "";
        }
    }

    public class PlaylistInfo
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string ThumbnailUrl { get; set; }

        public PlaylistInfo()
        {
            Id = "";
            Title = "";
            Subtitle = "";
            ThumbnailUrl = "";
        }
    }

    public class PlaylistTrackInfo
    {
        public string VideoId { get; set; }
        public string PlaylistId { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Duration { get; set; }
        public string ThumbnailUrl { get; set; }
        public int Index { get; set; }

        public PlaylistTrackInfo()
        {
            VideoId = "";
            PlaylistId = "";
            Title = "";
            Artist = "";
            Duration = "";
            ThumbnailUrl = "";
        }
    }

    public class QueueItemInfo
    {
        public int Index { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Duration { get; set; }
        public string ThumbnailUrl { get; set; }
        public bool IsPlaying { get; set; }

        public QueueItemInfo()
        {
            Title = "";
            Artist = "";
            Duration = "";
            ThumbnailUrl = "";
        }
    }

    public class BlockedWindowEvent
    {
        public DateTime Timestamp { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }

        public BlockedWindowEvent()
        {
            Timestamp = DateTime.Now;
            ProcessName = "";
            WindowTitle = "";
        }
    }
}
