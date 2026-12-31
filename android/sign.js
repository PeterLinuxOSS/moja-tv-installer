// Signs an APK outside of GitHub, so the key never leaves this computer. Java 8 and Google's apksig library:
//   jjs -cp apksig.jar android/sign.js -- in.apk out.apk android-key.pk8 android-cert.pem
var F = java.io.File, Files = java.nio.file.Files, S = com.android.apksig.ApkSigner, List = java.util.Collections;
var key = java.security.KeyFactory.getInstance('RSA').generatePrivate(new java.security.spec.PKCS8EncodedKeySpec(Files.readAllBytes(new F(arguments[2]).toPath())));
var at = new java.io.FileInputStream(arguments[3]), cert = java.security.cert.CertificateFactory.getInstance('X.509').generateCertificate(at); at.close();
var who = new S.SignerConfig.Builder('mojatv', key, List.singletonList(cert)).build();
new S.Builder(List.singletonList(who)).setInputApk(new F(arguments[0])).setOutputApk(new F(arguments[1])).setOtherSignersSignaturesPreserved(false).setV1SigningEnabled(false).setV2SigningEnabled(true).setV3SigningEnabled(true).setCreatedBy('Moja TV').build().sign();
var r = new com.android.apksig.ApkVerifier.Builder(new F(arguments[1])).build().verify();
print('verified ' + r.isVerified() + ', v2 ' + r.isVerifiedUsingV2Scheme() + ', v3 ' + r.isVerifiedUsingV3Scheme() + ', signers ' + r.getSignerCertificates().size() + ', ours ' + r.getSignerCertificates().get(0).equals(cert));
if (!r.isVerified()) { print(r.getErrors()); exit(1); }
