using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;

using MediaPlayerCore;
using MediaPlayerCore.Twitch;
using System;
using Vector2 = System.Numerics.Vector2;

namespace XivMediaPlayer.Windows {
  internal sealed partial class VideoWindow {
    public bool IsOpen {get;set;}
    public float Width => _plugin.Config.FloatWidth;
    private MediaManager _mediaManager;
    private readonly Plugin _plugin;
    private readonly ITextureProvider _textureProvider;
    private readonly IPluginLog _pluginLog;
    public TwitchFeedType FeedType = TwitchFeedType._720p;
    private bool resizing;
    private Vector2 grab, origin;
    private float startWidth;
    private Direct3D11VideoTexture _videoTexture;
    private IDalamudTextureWrap _blackFrame;
    private ulong _lastLoadedFrameCount = 0;

    private bool _disposed;
    private readonly object _textureLock = new object();
    
    public VideoWindow(Plugin plugin, ITextureProvider textureProvider, IPluginLog pluginLog) {
      _plugin=plugin;
      _textureProvider=textureProvider;
      _pluginLog=pluginLog;
      CreateBlackFrame();
    }

    public void ResetBounds(){
      var c=_plugin.Config;
      c.FloatX=32;c.FloatY=72;c.FloatWidth=480;
      c.Save();
    }

    public MediaManager MediaManager { get => _mediaManager; set => _mediaManager = value; }



    /// <summary>
    /// Decodes the latest VLC frame into a texture.
    /// Called every frame from Plugin.OnDraw(), regardless of window visibility,
    /// so the world renderer can get fresh frames even when the ImGui window is closed.
    /// </summary>
        private byte[] _localFrameBuffer = Array.Empty<byte>();

        public void ResetForNewMedia() {
            lock (_textureLock) {
                _videoTexture?.Dispose();
                _videoTexture = null;
            }
            _localFrameBuffer = Array.Empty<byte>();
            _lastLoadedFrameCount = 0;
        }

        public void UpdateFrame() {
      if (_disposed || _mediaManager == null) return;

      try {
        bool needsUpdate = false;
        ulong frameCount = 0;
        int frameWidth = 0;
          int frameHeight = 0;
          int trueWidth = 0;
          int trueHeight = 0;

        lock (_mediaManager.FrameLock) {
          frameCount = _mediaManager.LastFrameCount;
          frameWidth = _mediaManager.LastFrameWidth;
            frameHeight = _mediaManager.LastFrameHeight;
            trueWidth = _mediaManager.LastFrameTrueWidth;
            trueHeight = _mediaManager.LastFrameTrueHeight;

          if (frameWidth == 0 || frameHeight == 0 || _mediaManager.LastFrame == null || _mediaManager.LastFrame.Length == 0) {
            return;
          }

          if (_lastLoadedFrameCount != frameCount) {
             if (_localFrameBuffer.Length != _mediaManager.LastFrame.Length) {
                 _localFrameBuffer = new byte[_mediaManager.LastFrame.Length];
             }
             // Zero-copy pointer swap!
             var temp = _localFrameBuffer;
             _localFrameBuffer = _mediaManager.LastFrame;
             _mediaManager.LastFrame = temp;
             needsUpdate = true;
          }
        }

        if (needsUpdate) {
            lock (_textureLock) {
              if (_disposed) return;
              if (_videoTexture == null || _videoTexture.Width != frameWidth || _videoTexture.Height != frameHeight) {
                _videoTexture?.Dispose();
                _videoTexture = new Direct3D11VideoTexture(frameWidth, frameHeight);
              }
              _videoTexture.Update(_localFrameBuffer, frameWidth, frameHeight);
              _lastLoadedFrameCount = frameCount;
            }
        }

        // Keep true dimensions in sync even between GPU uploads (needed for aspect ratio).
        if (_videoTexture != null && (trueWidth > 0 || trueHeight > 0)) {
            lock (_textureLock) {
              if (_disposed || _videoTexture == null) return;
              if (trueWidth > 0) _videoTexture.TrueWidth = trueWidth;
              if (trueHeight > 0) _videoTexture.TrueHeight = trueHeight;
            }
        }
      } catch (Exception e) {
        _pluginLog.Warning(e, e.Message);
      }
    }

    private void DrawSurface(ImDrawListPtr draw, IntPtr handle, Vector2 pos, Vector2 size, Vector2 uv,float sourceAspect){
      uint Tint(uint color)=>FloatLayout.Tint(color,_plugin.Config.FloatTransparency);
      if(handle!=IntPtr.Zero){
        var texture=System.Runtime.CompilerServices.Unsafe.As<IntPtr,ImTextureID>(ref handle);
        var fit=XivCircle.VideoFit.Scale(size.X/size.Y,sourceAspect);
        if(fit!=Vector2.One){
          // Keep the bars outside the image so the game remains visible through the video.
          var pad=size*(Vector2.One-fit)*0.5f;
          var strip=pad.X>0?new Vector2(pad.X,size.Y):new Vector2(size.X,pad.Y);
          draw.AddRectFilled(pos,pos+strip,Tint(0xff000000));
          draw.AddRectFilled(pos+size-strip,pos+size,Tint(0xff000000));
          pos+=pad;
          size*=fit;
        }
        draw.AddImage(texture,pos,pos+size,Vector2.Zero,uv,Tint(0xffffffff));
        return;
      }
      // The idle surface is purely visual, including when the float is click-through.
      draw.AddRectFilled(pos,pos+size,Tint(0x59251b14));
      draw.AddRect(pos+Vector2.One,pos+size-Vector2.One,Tint(0x99ffffff));
      const string caption="等待播放";
      var label=ImGui.CalcTextSize(caption);
      if(size.X>label.X+16 && size.Y>label.Y+8)
        draw.AddText(pos+(size-label)*0.5f,Tint(0xccffffff),caption);
    }

    public void Draw(System.Collections.Generic.List<Networking.Models.TvPlacement> screens,string context){
      if(!IsOpen||_disposed)return;
      var c=_plugin.Config;
      var view=ImGui.GetMainViewport();
      if(view.Size.X<1||view.Size.Y<1)return;
      IntPtr handle;
      int w,h,tw,th;
      if(_plugin.Shared){
        handle=_plugin.Circle?.Texture??IntPtr.Zero;
        w=tw=_plugin.Circle.FrameWidth;h=th=_plugin.Circle.FrameHeight;
      }else GetCurrentVideoTexture(out handle,out w,out h,out tw,out th,allowBlackFrame:false);
      if(handle==IntPtr.Zero||w<=0||h<=0){
        handle=IntPtr.Zero;w=tw=16;h=th=9;
      }
      if(tw<=0||tw>w)tw=w;
      if(th<=0||th>h)th=h;
      float sourceAspect=(float)tw/th;
      float aspect=_plugin.Shared||sourceAspect<1?16f/9:sourceAspect;
      var box=FloatLayout.Fit(view.Size,c.FloatX,c.FloatY,c.FloatWidth,aspect);
      var pos=view.Pos+box.Pos;
      var uv=new Vector2((float)tw/w,(float)th/h);
      if(c.FloatLocked){
        // No ImGui window, input item, or focus target exists in locked mode.
        DrawSurface(ImGui.GetBackgroundDrawList(view),handle,pos,box.Size,uv,sourceAspect);
        return;
      }
      float barHeight=2*ImGui.GetFrameHeight()+12;
      if(view.Size.Y<=barHeight+32)return;
      var area=new Vector2(view.Size.X,view.Size.Y-barHeight);
      if(box.Size.Y>area.Y)box=FloatLayout.Fit(area,c.FloatX,c.FloatY,c.FloatWidth,aspect);
      var layout=FloatLayout.PlaceBar(view.Size.Y,box.Pos.Y,box.Size.Y,barHeight);
      var top=view.Pos+new Vector2(box.Pos.X,layout.Top);
      pos=top+new Vector2(0,layout.VideoOffset);
      ImGui.SetNextWindowPos(top,ImGuiCond.Always);
      ImGui.SetNextWindowSize(box.Size+new Vector2(0,barHeight),ImGuiCond.Always);
      ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding,Vector2.Zero);
      ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize,0f);
      bool visible=ImGui.Begin("###XivCircleFloatEdit",ImGuiWindowFlags.NoDecoration|ImGuiWindowFlags.NoMove|
        ImGuiWindowFlags.NoBackground|ImGuiWindowFlags.NoSavedSettings|ImGuiWindowFlags.NoFocusOnAppearing|
        ImGuiWindowFlags.NoScrollWithMouse|ImGuiWindowFlags.NoNav);
      try{
        if(!visible)return;
        var draw=ImGui.GetWindowDrawList();
        DrawSurface(draw,handle,pos,box.Size,uv,sourceAspect);
        ImGui.SetCursorScreenPos(pos);
        ImGui.InvisibleButton("##drag",box.Size);
        var mouse=ImGui.GetMousePos();
        if(ImGui.IsItemActivated()){
          grab=mouse;origin=pos-view.Pos;startWidth=box.Size.X;
          resizing=mouse.X>pos.X+box.Size.X-24&&mouse.Y>pos.Y+box.Size.Y-24;
        }
        if(ImGui.IsItemHovered()||ImGui.IsItemActive()){
          var corner=pos+box.Size;
          draw.AddTriangleFilled(corner,corner-new Vector2(16,0),corner-new Vector2(0,16),0xaaffffff);
        }
        if(ImGui.IsItemActive()&&ImGui.IsMouseDragging(ImGuiMouseButton.Left)){
          var delta=mouse-grab;
          var next=resizing?origin:origin+delta;
          float width=resizing?startWidth+(Math.Abs(delta.X)>Math.Abs(delta.Y)?delta.X:delta.Y*aspect):startWidth;
          var moved=FloatLayout.Fit(view.Size,next.X,next.Y,width,aspect);
          c.FloatX=moved.Pos.X;c.FloatY=moved.Pos.Y;c.FloatWidth=moved.Size.X;
        }
        if(ImGui.IsItemDeactivated())c.Save();
        DrawBar(top+new Vector2(0,layout.BarOffset),box.Size.X,barHeight,screens,context);
      }finally{ImGui.End();ImGui.PopStyleVar(2);}
    }

    public void MarkDisposed() {
      lock (_textureLock) {
        _disposed = true;
        _videoTexture?.Dispose();
        _videoTexture = null;
        _blackFrame?.Dispose();
        _blackFrame = null;
      }
    }

    /// <summary>
    /// Returns the current video frame texture pointer and dimensions,
    /// or a black 16:9 placeholder if no video is playing.
    /// </summary>
    public void GetCurrentVideoTexture(out IntPtr srv, out int width, out int height, out int trueWidth, out int trueHeight, bool allowBlackFrame=true) {
        trueWidth = 0;
        trueHeight = 0;
      lock (_textureLock) {
        if (!_plugin.Shared && _videoTexture != null && _videoTexture.ImGuiHandle != IntPtr.Zero) {
            srv = _videoTexture.ImGuiHandle;
            width = _videoTexture.Width;
            height = _videoTexture.Height;
            trueWidth = _videoTexture.TrueWidth;
            trueHeight = _videoTexture.TrueHeight;
        } else if (allowBlackFrame && _blackFrame != null) {
            var handle = _blackFrame.Handle;
            srv = System.Runtime.CompilerServices.Unsafe.As<Dalamud.Bindings.ImGui.ImTextureID, IntPtr>(ref handle);
            width = _blackFrame.Width;
            height = _blackFrame.Height;
        } else {
            srv = IntPtr.Zero;
            width = 16;
            height = 9;
        }
      }

      // Prefer live frame metadata over cached texture fields.
      if (_mediaManager != null && (trueWidth <= 0 || trueHeight <= 0)) {
          lock (_mediaManager.FrameLock) {
              if (_mediaManager.LastFrameTrueWidth > 0) trueWidth = _mediaManager.LastFrameTrueWidth;
              if (_mediaManager.LastFrameTrueHeight > 0) trueHeight = _mediaManager.LastFrameTrueHeight;
          }
      }
    }

    /// <summary>
    /// Creates a small black 16:9 texture as a placeholder.
    /// </summary>
    private void CreateBlackFrame() {
      try {
        int w = 16, h = 9;
        var pixels = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++) {
          pixels[i * 4 + 3] = 255;
        }
        _blackFrame = _textureProvider.CreateFromRaw(
          new Dalamud.Interface.Textures.RawImageSpecification(w, h, 28), pixels);
      } catch (Exception e) {
        _pluginLog.Warning(e, "[Media Player] Failed to create black placeholder texture.");
      }
    }

  }
}
