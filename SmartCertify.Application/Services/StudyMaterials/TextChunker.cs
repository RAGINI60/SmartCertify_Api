using System;
using SmartCertify.Application.Interfaces;
using SmartCertify.Domain.Models;

namespace SmartCertify.Application.Services;

public class TextChunker
{
 public static List<DocumentChunk> Chunk (IReadOnlyList<PdfPageText> pages, int chunkSize,int overlap)
    {
        var words=new List<(string Word,int Page)>();
        foreach(var page in pages){
            // null = split on ANY whitespace (spaces, tabs, newlines), not only ' '
            foreach(var word in page.Text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)){
                words.Add((word,page.PageNumber));

            }
        }
    
            var chunks=new List<DocumentChunk>();

            if(words.Count==0) return chunks;
            
            var step=Math.Max(1,chunkSize-overlap);
            for(int start = 0; start < words.Count; start += step)
                {
                    var slice=words.GetRange(start,Math.Min(chunkSize,words.Count-start));
                    chunks.Add(new DocumentChunk
                    {
                        ChunkIndex=chunks.Count,
                        PageStart=slice[0].Page,
                        PageEnd=slice[^1].Page,   // ^1 is the last element in the C#
                        Text=string.Join(' ',slice.Select(w=>w.Word))
                    });

                    // last chunk reached the end 
                    if(start+chunkSize>=words.Count) break;

                }

        return chunks;
    }
}

