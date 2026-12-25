using System;
using SmartCertify.Domain.Models;

namespace SmartCertify.Application.Services;

public class VectorMath
{
 
 public static byte[] ToBytes(float[] vector)
    {
        var bytes=new byte[vector.Length*sizeof(float)];
        Buffer.BlockCopy(vector,0,bytes,0,bytes.Length);
        return  bytes;
    }

    public static float[] ToFloats(byte[] bytes)
    {
        var vector=new float[bytes.Length/sizeof(float)];    
        Buffer.BlockCopy(bytes,0,vector,0,bytes.Length);
        return vector;
    }

    public static double Cosine(float[] a,float[] b)
    {
    if (a.Length != b.Length) throw new InvalidOperationException("Vectors have different sizes – was the embedding model changed?");
     
     double dot=0,normA=0,normB=0;

     for(int i = 0; i < a.Length; i++)
        {
            dot+=a[i]*b[i];
            normA+=a[i]*a[i];
            normB+=b[i]*b[i];
        }

        return normA==0 || normB==0 ?0: dot/(Math.Sqrt(normA)*Math.Sqrt(normB));
    }

    public static List<(DocumentChunk Chunk, double Score)> Rank(
    float[] query,
    IEnumerable<(DocumentChunk Chunk, float[] Vector)> items)
{
    var results = new List<(DocumentChunk Chunk, double Score)>();

    // Calculate similarity for every chunk
    foreach (var i in items)
    {
        double score = Cosine(query, i.Vector);

        results.Add((i.Chunk, score));
    }

    // Sort from highest score to lowest
    results = results
        .OrderByDescending(x => x.Score)
        .ToList();

    return results;
}

}
