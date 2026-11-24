using Digimezzo.Foundation.Core.Logging;
using Dopamine.Core.Base;
using Dopamine.Core.Extensions;
using Dopamine.Data.Entities;
using Dopamine.Data.Metadata;
using Dopamine.Data.Repositories;
using Dopamine.Services.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Dopamine.Services.Playback
{
    internal class QueueManager
    {
        private ITrackRepository trackRepository;
        private TrackViewModel currentTrack;
        private object queueLock = new object();
        private List<TrackViewModel> queue = new List<TrackViewModel>(); // Queued tracks in original order
        private List<TrackViewModel> playbackOrder = new List<TrackViewModel>(); // Playback order of the same queued entries

        public QueueManager(ITrackRepository trackRepository)
        {
            this.trackRepository = trackRepository;
        }

        public IList<TrackViewModel> Queue
        {
            get
            {
                lock (this.queueLock)
                {
                    return this.queue.ToList();
                }
            }
        }

        public int Count
        {
            get
            {
                lock (this.queueLock)
                {
                    return this.queue.Count;
                }
            }
        }

        public IList<QueuedTrack> GetSavedTracks(TrackViewModel progressTrack, long progressSeconds)
        {
            lock (this.queueLock)
            {
                return this.queue.Select((track, index) => new QueuedTrack
                {
                    Path = track.Path,
                    SafePath = track.SafePath,
                    OrderID = index,
                    IsPlaying = ReferenceEquals(track, this.currentTrack) ? 1 : 0,
                    ProgressSeconds = ReferenceEquals(track, this.currentTrack) && ReferenceEquals(track, progressTrack) ? progressSeconds : 0
                }).ToList();
            }
        }

        private void SetPlaybackOrder(bool shuffle)
        {
            this.playbackOrder = this.queue.ToList();

            if (shuffle)
            {
                // When a queued track is playing, keep that entry first and shuffle the rest.
                this.playbackOrder.Remove(this.currentTrack);
                this.playbackOrder = this.playbackOrder.Randomize();
                if (this.currentTrack != null)
                {
                    this.playbackOrder.Insert(0, this.currentTrack);
                }
            }
        }

        public Task ShuffleAsync()
        {
            return Task.Run(() =>
            {
                lock (this.queueLock)
                {
                    this.SetPlaybackOrder(true);
                }
            });
        }

        public Task UnShuffleAsync()
        {
            return Task.Run(() =>
            {
                lock (this.queueLock)
                {
                    this.SetPlaybackOrder(false);
                }
            });
        }

        public TrackViewModel CurrentTrack()
        {
            lock (this.queueLock)
            {
                return this.currentTrack ?? this.playbackOrder.FirstOrDefault();
            }
        }

        public TrackViewModel FirstTrack()
        {
            lock (this.queueLock)
            {
                return this.playbackOrder.FirstOrDefault();
            }
        }

        public Task<TrackViewModel> PreviousTrackAsync(LoopMode loopMode)
        {
            return Task.Run(() =>
            {
                lock (this.queueLock)
                {
                    if (loopMode == LoopMode.One)
                    {
                        return this.currentTrack;
                    }

                    int currentIndex = this.playbackOrder.IndexOf(this.currentTrack);
                    if (currentIndex > 0)
                    {
                        return this.playbackOrder[currentIndex - 1];
                    }

                    // When LoopMode.All is enabled, wrap to the end of the queue.
                    return loopMode == LoopMode.All ? this.playbackOrder.LastOrDefault() : null;
                }
            });
        }

        public Task<TrackViewModel> NextTrackAsync(LoopMode loopMode, bool returnToStart, TrackViewModel afterTrack = null)
        {
            return Task.Run(() =>
            {
                lock (this.queueLock)
                {
                    var track = afterTrack ?? this.currentTrack;
                    if (loopMode == LoopMode.One && track != null)
                    {
                        return this.playbackOrder.Contains(track) ? track : null;
                    }

                    int currentIndex = this.playbackOrder.IndexOf(track);
                    if (currentIndex + 1 < this.playbackOrder.Count)
                    {
                        return this.playbackOrder[currentIndex + 1];
                    }

                    // When LoopMode.All is enabled, wrap to the start of the queue.
                    return loopMode == LoopMode.All || returnToStart ? this.playbackOrder.FirstOrDefault() : null;
                }
            });
        }

        public async Task<EnqueueResult> EnqueueAsync(IList<TrackViewModel> tracks, bool shuffle, bool replaceQueue = false)
        {
            try
            {
                return await Task.Run(() =>
                {
                    var queuedEntries = tracks.Select(track => track.DeepCopy()).ToList();

                    lock (this.queueLock)
                    {
                        if (replaceQueue)
                        {
                            this.currentTrack = null;
                            this.queue.Clear();
                        }

                        this.queue.AddRange(queuedEntries);
                        this.SetPlaybackOrder(shuffle);
                    }

                    return new EnqueueResult { IsSuccess = true, EnqueuedTracks = queuedEntries };
                });
            }
            catch (Exception ex)
            {
                LogClient.Error("Error while enqueuing tracks. Exception: {0}", ex.Message);
                return new EnqueueResult { IsSuccess = false };
            }
        }

        public async Task<EnqueueResult> EnqueueNextAsync(IList<TrackViewModel> tracks)
        {
            try
            {
                return await Task.Run(() =>
                {
                    var queuedEntries = tracks.Select(track => track.DeepCopy()).ToList();

                    lock (this.queueLock)
                    {
                        var anchor = this.currentTrack ?? this.playbackOrder.FirstOrDefault();
                        this.queue.InsertRange(this.queue.IndexOf(anchor) + 1, queuedEntries);
                        this.playbackOrder.InsertRange(this.playbackOrder.IndexOf(anchor) + 1, queuedEntries);
                    }

                    return new EnqueueResult { IsSuccess = true, EnqueuedTracks = queuedEntries };
                });
            }
            catch (Exception ex)
            {
                LogClient.Error("Error while enqueuing tracks next. Exception: {0}", ex.Message);
                return new EnqueueResult { IsSuccess = false };
            }
        }

        public Task<DequeueResult> DequeueAsync(IList<TrackViewModel> tracks, bool matchByPath)
        {
            if (tracks == null)
            {
                return Task.FromResult(new DequeueResult { IsSuccess = false, DequeuedTracks = Array.Empty<TrackViewModel>() });
            }

            return Task.Run(() =>
            {
                lock (this.queueLock)
                {
                    IEnumerable<TrackViewModel> entries = tracks;
                    if (matchByPath)
                    {
                        var paths = new HashSet<string>(tracks.Select(track => track.SafePath));
                        entries = this.queue.Where(track => paths.Contains(track.SafePath));
                    }

                    var selected = new HashSet<TrackViewModel>(entries);
                    var dequeued = this.queue.Where(selected.Contains).ToList();
                    bool isPlayingTrackDequeued = this.currentTrack != null && selected.Contains(this.currentTrack);
                    TrackViewModel nextAvailableTrack = null;

                    if (isPlayingTrackDequeued)
                    {
                        // Find the first surviving successor in playback order before removing any entries.
                        int nextIndex = this.playbackOrder.IndexOf(this.currentTrack) + 1;
                        nextAvailableTrack = this.playbackOrder.Skip(nextIndex).FirstOrDefault(track => !selected.Contains(track));
                        this.currentTrack = null;
                    }

                    this.playbackOrder.RemoveAll(selected.Contains);
                    this.queue.RemoveAll(selected.Contains);

                    return new DequeueResult
                    {
                        IsSuccess = true,
                        DequeuedTracks = dequeued,
                        IsPlayingTrackDequeued = isPlayingTrackDequeued,
                        NextAvailableTrack = nextAvailableTrack
                    };
                }
            });
        }

        public bool TrySetCurrentTrack(TrackViewModel track)
        {
            lock (this.queueLock)
            {
                if (!this.queue.Contains(track))
                {
                    return false;
                }

                this.currentTrack = track;
                return true;
            }
        }

        public Task<bool> UpdateQueueOrderAsync(IList<TrackViewModel> tracks, bool isShuffled)
        {
            if (tracks == null || tracks.Count == 0)
            {
                return Task.FromResult(false);
            }

            return Task.Run(() =>
            {
                var reordered = tracks.ToList();
                lock (this.queueLock)
                {
                    if (reordered.Count != this.queue.Count || !new HashSet<TrackViewModel>(reordered).SetEquals(this.queue))
                    {
                        return false;
                    }

                    this.queue = reordered;

                    if (!isShuffled)
                    {
                        this.SetPlaybackOrder(false);
                    }

                    return true;
                }
            });
        }

        public async Task<UpdateQueueMetadataResult> UpdateMetadataAsync(IList<FileMetadata> fileMetadatas)
        {
            var result = new UpdateQueueMetadataResult();

            IList<Track> tracks = await this.trackRepository.GetTracksAsync(fileMetadatas.Select(x => x.Path).ToList());

            await Task.Run(() =>
            {
                lock (this.queueLock)
                {
                    if (this.queue.Count > 0)
                    {
                        // Queue
                        result.IsQueueChanged = true;

                        foreach (TrackViewModel trackViewModel in this.queue)
                        {
                            Track newTrack = tracks.Where(x => x.SafePath.Equals(trackViewModel.SafePath)).FirstOrDefault();

                            trackViewModel.UpdateTrack(newTrack);

                            // Playing track
                            if (ReferenceEquals(trackViewModel, this.currentTrack))
                            {
                                result.IsPlayingTrackChanged = true;
                            }
                        }
                    }
                }
            });

            return result;
        }

        public async Task UpdateQueueLanguageAsync()
        {
            await Task.Run(() =>
            {
                lock (this.queueLock)
                {
                    foreach (TrackViewModel trackViewModel in this.queue)
                    {
                        trackViewModel.Refresh();
                    }
                }
            });
        }
    }
}
