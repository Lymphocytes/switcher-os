using System.Security.Cryptography;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Operators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Pkcs;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;
using Org.BouncyCastle.X509;

namespace LinkCore;

/// <summary>
/// This PC's own key and certificate, made once. Phones remember the certificate's fingerprint when they pair,
/// so nobody else on the network can pose as this PC.
/// </summary>
public sealed class Identity
{
    public readonly byte[] CertDer, Fingerprint;
    public readonly string PcId;
    readonly AsymmetricKeyParameter _key;

    Identity(byte[] cert, AsymmetricKeyParameter key)
    {
        CertDer = cert; _key = key;
        Fingerprint = SHA256.HashData(cert);
        PcId = Convert.ToHexString(Fingerprint, 0, 8).ToLowerInvariant();
    }

    public static Identity Create()
    {
        var rnd = new SecureRandom();
        var gen = new ECKeyPairGenerator();
        gen.Init(new ECKeyGenerationParameters(SecObjectIdentifiersP256, rnd));
        var kp = gen.GenerateKeyPair();
        var c = new X509V3CertificateGenerator();
        var name = new X509Name("CN=Link to Switch");
        c.SetSerialNumber(new BigInteger(120, rnd).Abs().Add(BigInteger.One));
        c.SetIssuerDN(name); c.SetSubjectDN(name);
        c.SetNotBefore(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        c.SetNotAfter(new DateTime(2060, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        c.SetPublicKey(kp.Public);
        var cert = c.Generate(new Asn1SignatureFactory("SHA256WITHECDSA", kp.Private, rnd));
        return new Identity(cert.GetEncoded(), kp.Private);
    }

    static Org.BouncyCastle.Asn1.DerObjectIdentifier SecObjectIdentifiersP256 => Org.BouncyCastle.Asn1.X9.X9ObjectIdentifiers.Prime256v1;

    public byte[] Save()
    {
        var k = PrivateKeyInfoFactory.CreatePrivateKeyInfo(_key).GetEncoded();
        using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
        w.Write(1); w.Write(CertDer.Length); w.Write(CertDer); w.Write(k.Length); w.Write(k);
        return ms.ToArray();
    }

    public static Identity Load(byte[] d)
    {
        using var r = new BinaryReader(new MemoryStream(d));
        if (r.ReadInt32() != 1) throw new InvalidDataException("identity file");
        var cert = r.ReadBytes(r.ReadInt32()); var k = r.ReadBytes(r.ReadInt32());
        return new Identity(cert, PrivateKeyFactory.CreateKey(k));
    }

    /// <summary>Does the TLS handshake as the server and returns the encrypted stream.</summary>
    public Stream Accept(Stream raw)
    {
        var p = new TlsServerProtocol(raw);
        p.Accept(new Server(this));
        return p.Stream;
    }

    sealed class Server : DefaultTlsServer
    {
        readonly Identity _id;
        public Server(Identity id) : base(new BcTlsCrypto(new SecureRandom())) => _id = id;
        // Only TLS 1.3: every phone the app runs on (Android 10 and later) has it.
        protected override ProtocolVersion[] GetSupportedVersions() => ProtocolVersion.TLSv13.Only();
        protected override int[] GetSupportedCipherSuites() => new[] { CipherSuite.TLS_AES_128_GCM_SHA256, CipherSuite.TLS_AES_256_GCM_SHA384, CipherSuite.TLS_CHACHA20_POLY1305_SHA256 };
        public override int GetHandshakeTimeoutMillis() => 10000;
        public override TlsCredentials GetCredentials()
        {
            var crypto = (BcTlsCrypto)Crypto;
            var chain = new Certificate(TlsUtilities.EmptyBytes, new[] { new CertificateEntry(crypto.CreateCertificate(_id.CertDer), null) });
            return new BcDefaultTlsCredentialedSigner(new TlsCryptoParameters(m_context), crypto, _id._key, chain, new SignatureAndHashAlgorithm(Org.BouncyCastle.Tls.HashAlgorithm.sha256, SignatureAlgorithm.ecdsa));
        }
    }
}
