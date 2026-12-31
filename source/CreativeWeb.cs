using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Media.Imaging;
namespace RelayDesk;

internal static class CreativeWeb{
    public static async Task<BitmapSource> Generate(CreativeData d,CancellationToken ct,HttpMessageHandler? handler=null){
        if(d.Port is <1024 or >65535)throw new ArgumentException("Enter a port from 1024 to 65535.");
        if(string.IsNullOrWhiteSpace(d.Prompt)||d.Prompt.Length>1600)throw new ArgumentException("Describe an original image in 1–1600 characters.");
        using var client=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false}){
            Timeout=TimeSpan.FromMinutes(4),MaxResponseContentBufferSize=12*1024*1024
        };
        using var response=await client.PostAsJsonAsync($"http://127.0.0.1:{d.Port}/sdapi/v1/txt2img",new {
            prompt=d.Prompt,seed=d.Seed,width=768,height=432,steps=22,batch_size=1,n_iter=1,do_not_save_grid=true,do_not_save_samples=true
        },ct);
        response.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var bytes=doc.RootElement.GetProperty("images")[0].GetBytesFromBase64();
        if(bytes.Length<16||!(bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||bytes[0]==255&&bytes[1]==216&&bytes[2]==255))
            throw new InvalidDataException("WebUI must return PNG or JPEG.");
        using var stream=new MemoryStream(bytes);
        var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
        var frame=decoder.Frames[0];
        if(frame.PixelWidth>2048||frame.PixelHeight>2048)throw new InvalidDataException("WebUI returned a frame over 2048 px.");
        var bitmap=new WriteableBitmap(frame);bitmap.Freeze();return bitmap;
    }
}
