using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Vortice.Direct3D11;

namespace XivCircle;

internal sealed class FrameUpload : IDisposable {
    ID3D11Resource resource;
    ID3D11DeviceContext context;
    bool legacy;
    public void Dispose(){
        context?.Dispose();context=null;
        resource?.Dispose();resource=null;
    }
    internal unsafe IDalamudTextureWrap Write(ITextureProvider provider,IDalamudTextureWrap previous,byte[] pixels,int width,int height){
        var spec=RawImageSpecification.Bgra32(width,height);
        if(!legacy){
            IDalamudTextureWrap created=null;
            try{
                if(resource==null||previous==null||previous.Width!=width||previous.Height!=height){
                    Dispose();
                    created=provider.CreateEmpty(spec,false,true);
                    var handle=created.Handle;
                    IntPtr ptr=Unsafe.As<ImTextureID,IntPtr>(ref handle);
                    if(ptr==IntPtr.Zero)throw new InvalidOperationException();
                    // The Dalamud wrap retains its own SRV reference.
                    Marshal.AddRef(ptr);
                    using var srv=new ID3D11ShaderResourceView(ptr);
                    resource=srv.Resource;
                    using var device=resource.Device;
                    context=device.ImmediateContext;
                }
                var mapped=context.Map(resource,0,MapMode.WriteDiscard,Vortice.Direct3D11.MapFlags.None);
                try{
                    int row=width*4;
                    if(mapped.DataPointer==IntPtr.Zero||mapped.RowPitch<row)throw new InvalidOperationException();
                    if(mapped.RowPitch==row)Marshal.Copy(pixels,0,mapped.DataPointer,row*height);
                    else for(int y=0;y<height;y++)
                        Marshal.Copy(pixels,y*row,mapped.DataPointer+y*(int)mapped.RowPitch,row);
                }finally{context.Unmap(resource,0);}
                return created??previous;
            }catch(Exception){
                created?.Dispose();Dispose();legacy=true;
            }
        }
        return provider.CreateFromRaw(spec,pixels.AsSpan(0,width*height*4));
    }
}
