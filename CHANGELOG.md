# Changelog

## [1.35.2](https://github.com/miracum/vfps/compare/v1.35.1...v1.35.2) (2026-12-13)


### Bug Fixes

* include s3 in demo compose ([#489](https://github.com/miracum/vfps/issues/489)) ([77089ba](https://github.com/miracum/vfps/commit/77089bafb83ee53aedb2bbd494b3beb79d02ec1a))

## [1.35.1](https://github.com/miracum/vfps/compare/v1.35.0...v1.35.1) (2026-12-12)


### Bug Fixes

* **ui:** redirect / to /ui/ even without auth ([#487](https://github.com/miracum/vfps/issues/487)) ([92f80e1](https://github.com/miracum/vfps/commit/92f80e1521283944b323f9f9e989757f6f0e77df))


### Miscellaneous Chores

* **deps:** update github-actions ([#486](https://github.com/miracum/vfps/issues/486)) ([795428b](https://github.com/miracum/vfps/commit/795428be31f38df9d963184533b73cf83f4cb2fa))

## [1.35.0](https://github.com/miracum/vfps/compare/v1.34.1...v1.35.0) (2026-12-11)


### Features

* show skipped row reasons for csv import ([#479](https://github.com/miracum/vfps/issues/479)) ([3e3d1dc](https://github.com/miracum/vfps/commit/3e3d1dc7d27fe8aba095fe0c61900abae5f7262d))


### Bug Fixes

* **deps:** update all non-major dependencies ([#485](https://github.com/miracum/vfps/issues/485)) ([c1c74b0](https://github.com/miracum/vfps/commit/c1c74b0b195fa9991461abc6ee1857d5ff9cef84))
* faster exact-match search and page loading ([#481](https://github.com/miracum/vfps/issues/481)) ([c740208](https://github.com/miracum/vfps/commit/c74020818fc6f71e1d8bdf9b191ddbd7c77080d9))


### Miscellaneous Chores

* **deps:** update docker.io/library/postgres docker tag to v19 ([#482](https://github.com/miracum/vfps/issues/482)) ([ba62d98](https://github.com/miracum/vfps/commit/ba62d98fa4390779463fd98cac1c338e62c8ee19))
* **deps:** update github-actions ([#483](https://github.com/miracum/vfps/issues/483)) ([11ea012](https://github.com/miracum/vfps/commit/11ea01206ab57e1c231b6c63d69576219829b2ba))
* **deps:** update marocchino/sticky-pull-request-comment action to v4 ([#484](https://github.com/miracum/vfps/issues/484)) ([ca77a9c](https://github.com/miracum/vfps/commit/ca77a9cce18af35b04b9fb83520bff7a31427976))

## [1.34.1](https://github.com/miracum/vfps/compare/v1.34.0...v1.34.1) (2026-12-10)


### Bug Fixes

* handle pseudonym collisions gracefully ([#477](https://github.com/miracum/vfps/issues/477)) ([402dacd](https://github.com/miracum/vfps/commit/402dacdf30295893a32ef64f79ac0f8def77cc92))

## [1.34.0](https://github.com/miracum/vfps/compare/v1.33.4...v1.34.0) (2026-12-06)


### Features

* fast path for postgres 19 upsert ([#475](https://github.com/miracum/vfps/issues/475)) ([8601b21](https://github.com/miracum/vfps/commit/8601b21889fb19b02df3536da26bf37adb154d92))

## [1.33.4](https://github.com/miracum/vfps/compare/v1.33.3...v1.33.4) (2026-12-06)


### Bug Fixes

* added missing http client instrumentation ([#473](https://github.com/miracum/vfps/issues/473)) ([adc1029](https://github.com/miracum/vfps/commit/adc10291a9e1cef5c2ad58a211b44eb00d9f298c))

## [1.33.3](https://github.com/miracum/vfps/compare/v1.33.2...v1.33.3) (2026-12-05)


### Bug Fixes

* fixed navigation error and refactored UI ([#471](https://github.com/miracum/vfps/issues/471)) ([009b63f](https://github.com/miracum/vfps/commit/009b63f6472dcc8ef8d7f9f0e3d18d8e0cfcca7a))

## [1.33.2](https://github.com/miracum/vfps/compare/v1.33.1...v1.33.2) (2026-12-05)


### Bug Fixes

* **ui:** replace pseudonymize into button with icon ([#469](https://github.com/miracum/vfps/issues/469)) ([4f936e9](https://github.com/miracum/vfps/commit/4f936e94d634280b1181a9390bd7390796e7a990))

## [1.33.1](https://github.com/miracum/vfps/compare/v1.33.0...v1.33.1) (2026-12-05)


### Bug Fixes

* **ui:** user display name ([#467](https://github.com/miracum/vfps/issues/467)) ([6cddf9d](https://github.com/miracum/vfps/commit/6cddf9d78ba1367b7142f741f5b5727f84a420d2))

## [1.33.0](https://github.com/miracum/vfps/compare/v1.32.1...v1.33.0) (2026-12-04)


### Features

* store who created a pseudonym ([#465](https://github.com/miracum/vfps/issues/465)) ([57c7319](https://github.com/miracum/vfps/commit/57c731933f0abfaad9a8c70580d287a3f1347a03))

## [1.32.1](https://github.com/miracum/vfps/compare/v1.32.0...v1.32.1) (2026-12-04)


### Bug Fixes

* tune initial pseudonym list load ([#463](https://github.com/miracum/vfps/issues/463)) ([57a9d94](https://github.com/miracum/vfps/commit/57a9d94902e512a42c1b36291abc5d6ba1376d7d))

## [1.32.0](https://github.com/miracum/vfps/compare/v1.31.3...v1.32.0) (2026-12-03)


### Features

* replace cells with unknown pseudonym in csv processing with fixed value ([#461](https://github.com/miracum/vfps/issues/461)) ([e063af7](https://github.com/miracum/vfps/commit/e063af72628c7e0778e9725b79847557e0ea7f5f))

## [1.31.3](https://github.com/miracum/vfps/compare/v1.31.2...v1.31.3) (2026-11-30)


### Bug Fixes

* **ui:** revert back to system font ([#459](https://github.com/miracum/vfps/issues/459)) ([f195a8a](https://github.com/miracum/vfps/commit/f195a8aadb1101cedd58a4226cdb99586050f576))

## [1.31.2](https://github.com/miracum/vfps/compare/v1.31.1...v1.31.2) (2026-11-29)


### Bug Fixes

* db migration and ui crash on regex validation error ([#456](https://github.com/miracum/vfps/issues/456)) ([d6665f8](https://github.com/miracum/vfps/commit/d6665f8f54efdc1aca6dafeaf2c5b381710f4336))
* refactor error handling and fixed related errors ([#458](https://github.com/miracum/vfps/issues/458)) ([ff3f46f](https://github.com/miracum/vfps/commit/ff3f46f072f9363550c238c4288a023eac9508cf))

## [1.31.1](https://github.com/miracum/vfps/compare/v1.31.0...v1.31.1) (2026-11-29)


### Bug Fixes

* security review ([#454](https://github.com/miracum/vfps/issues/454)) ([ece3349](https://github.com/miracum/vfps/commit/ece3349bab2f26576245c0d7207b1c894afc8677))

## [1.31.0](https://github.com/miracum/vfps/compare/v1.30.0...v1.31.0) (2026-11-29)


### Features

* **ui:** ui overhaul ([#452](https://github.com/miracum/vfps/issues/452)) ([0870c43](https://github.com/miracum/vfps/commit/0870c43c1986331a83417cbf81cc072a19f91b55))

## [1.30.0](https://github.com/miracum/vfps/compare/v1.29.2...v1.30.0) (2026-11-22)


### Features

* added batch (csv) processing api and alerting ([#450](https://github.com/miracum/vfps/issues/450)) ([5311f2e](https://github.com/miracum/vfps/commit/5311f2ef494959104a2fe9673e341302c133e805))

## [1.29.2](https://github.com/miracum/vfps/compare/v1.29.1...v1.29.2) (2026-11-20)


### Miscellaneous Chores

* **deps:** consistently bump all deps to v11 ([#448](https://github.com/miracum/vfps/issues/448)) ([b1a6c7d](https://github.com/miracum/vfps/commit/b1a6c7d1afa4c60bfce93842a912884e75886d4d))

## [1.29.1](https://github.com/miracum/vfps/compare/v1.29.0...v1.29.1) (2026-11-20)


### Bug Fixes

* **ui:** revisions in the UI ([#446](https://github.com/miracum/vfps/issues/446)) ([d2647f5](https://github.com/miracum/vfps/commit/d2647f578473c87103513a46e090ce434b27883d))

## [1.29.0](https://github.com/miracum/vfps/compare/v1.28.1...v1.29.0) (2026-11-19)


### Features

* **ui:** clearer naming around token permissions ([#444](https://github.com/miracum/vfps/issues/444)) ([5889998](https://github.com/miracum/vfps/commit/5889998d42ae3e6a2c93ac2b24c2b5c03e228022))

## [1.28.1](https://github.com/miracum/vfps/compare/v1.28.0...v1.28.1) (2026-11-16)


### Miscellaneous Chores

* **deps:** updated to .net 11 ([#442](https://github.com/miracum/vfps/issues/442)) ([797135b](https://github.com/miracum/vfps/commit/797135b47a1c8d3c630447578689b9f9149c1f2a))

## [1.28.0](https://github.com/miracum/vfps/compare/v1.27.0...v1.28.0) (2026-11-08)


### Features

* implemented MII FHIR API endpoints ([#440](https://github.com/miracum/vfps/issues/440)) ([e0ad899](https://github.com/miracum/vfps/commit/e0ad89917c3a52b17116f51001dfa1e786feda5a))

## [1.27.0](https://github.com/miracum/vfps/compare/v1.26.0...v1.27.0) (2026-11-05)


### Features

* **ui:** UI revision via impeccable ([#437](https://github.com/miracum/vfps/issues/437)) ([29d4d9f](https://github.com/miracum/vfps/commit/29d4d9f934d36a186f93161d2ecb4a3f84c03493))


### Bug Fixes

* **deps:** update all non-major dependencies ([#434](https://github.com/miracum/vfps/issues/434)) ([ce831aa](https://github.com/miracum/vfps/commit/ce831aa402fc20cd2691afa0f68f5ef1bf5bb7ae))


### Miscellaneous Chores

* **deps:** lock file maintenance ([#435](https://github.com/miracum/vfps/issues/435)) ([a7ce729](https://github.com/miracum/vfps/commit/a7ce729559e6b4963737a6195c5d5956a3a47160))
* **deps:** update all digest updates ([#431](https://github.com/miracum/vfps/issues/431)) ([59cc583](https://github.com/miracum/vfps/commit/59cc58337ea9868952b77cb412cc246b070b0fab))
* **deps:** update dotnet sdk and runtime ([#432](https://github.com/miracum/vfps/issues/432)) ([fd57075](https://github.com/miracum/vfps/commit/fd57075bcbb08cc88aac4bafe42c35d5cb72773f))
* **deps:** update github-actions ([#433](https://github.com/miracum/vfps/issues/433)) ([f21aea6](https://github.com/miracum/vfps/commit/f21aea60ad05b6e38579cce9846a7d3250c566ca))
* **deps:** updated to csvhelper v34 ([#438](https://github.com/miracum/vfps/issues/438)) ([6737b1d](https://github.com/miracum/vfps/commit/6737b1dda062055e2631fe666a1602cec040db9b))

## [1.26.0](https://github.com/miracum/vfps/compare/v1.25.1...v1.26.0) (2026-10-20)


### Features

* **ui:** show icons in the pills indicating the type of access grantee ([#429](https://github.com/miracum/vfps/issues/429)) ([b5e1e22](https://github.com/miracum/vfps/commit/b5e1e2214a75dd82de11d90885409288244ad3d0))


### Performance Improvements

* pool db context ([#427](https://github.com/miracum/vfps/issues/427)) ([21a0e86](https://github.com/miracum/vfps/commit/21a0e86f37492e9665f5c2c5c0e7aa620b873e0d))

## [1.25.1](https://github.com/miracum/vfps/compare/v1.25.0...v1.25.1) (2026-10-18)


### Bug Fixes

* **ui:** projects ui updates ([#425](https://github.com/miracum/vfps/issues/425)) ([3f3ef33](https://github.com/miracum/vfps/commit/3f3ef33237fcd40b6246e1398fd737248f78182e))

## [1.25.0](https://github.com/miracum/vfps/compare/v1.24.1...v1.25.0) (2026-10-15)


### Features

* added projects to group multiple namespaces ([#421](https://github.com/miracum/vfps/issues/421)) ([6329d43](https://github.com/miracum/vfps/commit/6329d434d2973ce670ee90ba12d25a00f990a2e8))
* support for importing existing pseudonyms ([#423](https://github.com/miracum/vfps/issues/423)) ([bdca57c](https://github.com/miracum/vfps/commit/bdca57cab31c0494a7b488a96b182929a06accf6))


### Bug Fixes

* regex e2e test race condition ([#424](https://github.com/miracum/vfps/issues/424)) ([fc6512e](https://github.com/miracum/vfps/commit/fc6512e576fb75098200078a84184b416668e671))

## [1.24.1](https://github.com/miracum/vfps/compare/v1.24.0...v1.24.1) (2026-10-14)


### Miscellaneous Chores

* **deps:** update all non-major dependencies ([#419](https://github.com/miracum/vfps/issues/419)) ([aee1772](https://github.com/miracum/vfps/commit/aee177238f39218b28e7fb17480ce556087ae1f6))
* **deps:** update dotnet sdk and runtime ([#417](https://github.com/miracum/vfps/issues/417)) ([3dd391a](https://github.com/miracum/vfps/commit/3dd391a629646b17a784b0ca02beb8af3655f843))
* **deps:** update github-actions ([#418](https://github.com/miracum/vfps/issues/418)) ([f4bd46b](https://github.com/miracum/vfps/commit/f4bd46bbfc84a3f0ab5d239d999cf0475d694d16))

## [1.24.0](https://github.com/miracum/vfps/compare/v1.23.2...v1.24.0) (2026-10-14)


### Features

* support editing a namespace after creation ([#413](https://github.com/miracum/vfps/issues/413)) ([7c8cdfd](https://github.com/miracum/vfps/commit/7c8cdfd3536e46749cfc158f5e939dfb11b8ee45))


### Documentation

* added a screenshot to the getting started guide ([#415](https://github.com/miracum/vfps/issues/415)) ([1394ca5](https://github.com/miracum/vfps/commit/1394ca5d08d620aa7379015972e6753e85a89d8d))

## [1.23.2](https://github.com/miracum/vfps/compare/v1.23.1...v1.23.2) (2026-10-13)


### Miscellaneous Chores

* **deps:** update github-actions ([#408](https://github.com/miracum/vfps/issues/408)) ([3d27282](https://github.com/miracum/vfps/commit/3d27282387045efc1dde723e4944301256a1c766))
* fix labels ([#409](https://github.com/miracum/vfps/issues/409)) ([ce4180f](https://github.com/miracum/vfps/commit/ce4180f2b01e8150f5f80e8fd041b5c0c4321e95))


### CI/CD

* bump miracum/.github shared workflows to v1.29.3 ([#411](https://github.com/miracum/vfps/issues/411)) ([489992b](https://github.com/miracum/vfps/commit/489992b64700d5a6275b72c0917d273208616e97))

## [1.23.1](https://github.com/miracum/vfps/compare/v1.23.0...v1.23.1) (2026-10-13)


### Bug Fixes

* added dashboard and show search related errors in UI ([#406](https://github.com/miracum/vfps/issues/406)) ([1ecb416](https://github.com/miracum/vfps/commit/1ecb416d5752ea36a34d7c4b608fdfb5268ea309))

## [1.23.0](https://github.com/miracum/vfps/compare/v1.22.5...v1.23.0) (2026-10-13)


### Features

* added gRPC/REST Append method to add newly generated pseudonyms to a multi-psn namespace ([#404](https://github.com/miracum/vfps/issues/404)) ([03f1ec4](https://github.com/miracum/vfps/commit/03f1ec4660c8942a5e241d31c6a4ed2d62fbed24))

## [1.22.5](https://github.com/miracum/vfps/compare/v1.22.4...v1.22.5) (2026-10-11)


### Bug Fixes

* **ui:** show searching indicator and require button or enter to search ([#402](https://github.com/miracum/vfps/issues/402)) ([79b3eaf](https://github.com/miracum/vfps/commit/79b3eaf28407747d4138772a917f79655ea80151))


### Miscellaneous Chores

* **deps:** lock file maintenance ([#391](https://github.com/miracum/vfps/issues/391)) ([4ac6c57](https://github.com/miracum/vfps/commit/4ac6c574e8c105fbc4b52479ad961b1210aac588))

## [1.22.4](https://github.com/miracum/vfps/compare/v1.22.3...v1.22.4) (2026-10-04)


### Bug Fixes

* image provenance bug in ci - already fixed in shared workflow ([#399](https://github.com/miracum/vfps/issues/399)) ([efc6886](https://github.com/miracum/vfps/commit/efc6886c6f985b9700219cad0ac43bef1578cf27))

## [1.22.3](https://github.com/miracum/vfps/compare/v1.22.2...v1.22.3) (2026-10-04)


### Bug Fixes

* silence kerberos warning and added cold-start time to docs ([#397](https://github.com/miracum/vfps/issues/397)) ([9e1763c](https://github.com/miracum/vfps/commit/9e1763c16d311b60d538e3aac84cf5bb3c895d07))


### Documentation

* fix so release please doesnt replace 127.0.0.1 with a version tag ([a4fd5e5](https://github.com/miracum/vfps/commit/a4fd5e534f0988f506ea9232bda6eb4a1ad49220))


### CI/CD

* fix missing image tag env var ([e02bb98](https://github.com/miracum/vfps/commit/e02bb98ced5435fd3237f91b966e54293f5d8167))

## [1.22.2](https://github.com/miracum/vfps/compare/v1.22.1...v1.22.2) (2026-10-04)


### Documentation

* updated getting started guide to use compose ([#395](https://github.com/miracum/vfps/issues/395)) ([9afa1bb](https://github.com/miracum/vfps/commit/9afa1bb5aca2422567025a3860468b83f39376a9))


### Miscellaneous Chores

* publish getting started compose as an OCI artifact ([#393](https://github.com/miracum/vfps/issues/393)) ([8539040](https://github.com/miracum/vfps/commit/853904075ef1692f21b069ee78164ec35b886d76))

## [1.22.1](https://github.com/miracum/vfps/compare/v1.22.0...v1.22.1) (2026-10-03)


### Documentation

* added diagram showing a HA setup ([#385](https://github.com/miracum/vfps/issues/385)) ([1b9af43](https://github.com/miracum/vfps/commit/1b9af4318a7f1f7cd06eb1140c624a463459cfab))


### Miscellaneous Chores

* **deps:** update all digest updates ([#388](https://github.com/miracum/vfps/issues/388)) ([ea000a4](https://github.com/miracum/vfps/commit/ea000a4e64c1d76d0d2bf8e67d2fd94d0ae5f87d))
* **deps:** update all non-major dependencies ([#390](https://github.com/miracum/vfps/issues/390)) ([1ef6bcd](https://github.com/miracum/vfps/commit/1ef6bcdb7677137e164c1386d232ccf254394712))
* **deps:** update dotnet sdk and runtime ([#389](https://github.com/miracum/vfps/issues/389)) ([7efd95c](https://github.com/miracum/vfps/commit/7efd95c56c1a45f5dd2296626a8e6b57acb81922))


### CI/CD

* fix chaos test and ignore vfps images in renovate ([#387](https://github.com/miracum/vfps/issues/387)) ([6b93d82](https://github.com/miracum/vfps/commit/6b93d8294b061175f5a583c07b645e69c9a51a25))

## [1.22.0](https://github.com/miracum/vfps/compare/v1.21.0...v1.22.0) (2026-10-03)


### Features

* **ui:** nicer homepage ([#380](https://github.com/miracum/vfps/issues/380)) ([0393c97](https://github.com/miracum/vfps/commit/0393c97cad35348200b2757df648e4c881d5e419))


### Bug Fixes

* multi-replica and multi-import correctness checks ([#381](https://github.com/miracum/vfps/issues/381)) ([d9f089c](https://github.com/miracum/vfps/commit/d9f089cf95f696b53c26b30f618735dc2ebe8946))


### Documentation

* added documentation site ([#378](https://github.com/miracum/vfps/issues/378)) ([8c22f00](https://github.com/miracum/vfps/commit/8c22f001d49dc7e6d1f16267bdc26a4e772a7a68))
* screenshots and ui update ([#383](https://github.com/miracum/vfps/issues/383)) ([70e388e](https://github.com/miracum/vfps/commit/70e388e0cb4ada1ac128a9b61e119f7fcb6bb5d4))


### Miscellaneous Chores

* get rid od minio ([#376](https://github.com/miracum/vfps/issues/376)) ([b285ab5](https://github.com/miracum/vfps/commit/b285ab5dd8060a3ed00e02947fd28218f0892b92))

## [1.21.0](https://github.com/miracum/vfps/compare/v1.20.5...v1.21.0) (2026-10-01)


### Features

* added token expiration metrics ([#374](https://github.com/miracum/vfps/issues/374)) ([ee86060](https://github.com/miracum/vfps/commit/ee86060773417858dd650844dccb37cf8fc58221))

## [1.20.5](https://github.com/miracum/vfps/compare/v1.20.4...v1.20.5) (2026-10-01)


### Bug Fixes

* minor translation improvements ([#372](https://github.com/miracum/vfps/issues/372)) ([e4206c4](https://github.com/miracum/vfps/commit/e4206c4fab43c8d23a96249e6bffd34313409a26))

## [1.20.4](https://github.com/miracum/vfps/compare/v1.20.3...v1.20.4) (2026-09-28)


### Bug Fixes

* cap max pseudonyms and check for collisions ([#370](https://github.com/miracum/vfps/issues/370)) ([7269e28](https://github.com/miracum/vfps/commit/7269e2888ab62220bf054112bc851d87a54fab12))

## [1.20.3](https://github.com/miracum/vfps/compare/v1.20.2...v1.20.3) (2026-09-28)


### Bug Fixes

* improve throughput be reducing the db RTT ([#368](https://github.com/miracum/vfps/issues/368)) ([4e8cae4](https://github.com/miracum/vfps/commit/4e8cae4f9f8307b4c4ddac789cb2aaa1110470c1))

## [1.20.2](https://github.com/miracum/vfps/compare/v1.20.1...v1.20.2) (2026-09-25)


### Bug Fixes

* **ui:** replace skeleton with loading spinner ([#366](https://github.com/miracum/vfps/issues/366)) ([706ae7f](https://github.com/miracum/vfps/commit/706ae7f807acd9196defe5c49b8306ed6d008ac0))

## [1.20.1](https://github.com/miracum/vfps/compare/v1.20.0...v1.20.1) (2026-09-24)


### Bug Fixes

* namespace search bug due to concurrent searches, re-enabled pseudonym-level caching ([#364](https://github.com/miracum/vfps/issues/364)) ([b5f1ce1](https://github.com/miracum/vfps/commit/b5f1ce129baf94b6d07fc2f8b0eee12b51649ec3))

## [1.20.0](https://github.com/miracum/vfps/compare/v1.19.4...v1.20.0) (2026-09-23)


### Features

* **ui:** show table loading, display pseudonym count, removed hover tooltip, added input for the count for multi-psn namespaces ([#360](https://github.com/miracum/vfps/issues/360)) ([a5c6b18](https://github.com/miracum/vfps/commit/a5c6b181fcfb5cca182135d69d1fb63e0fdc8267))

## [1.19.4](https://github.com/miracum/vfps/compare/v1.19.3...v1.19.4) (2026-09-22)


### Build

* switch Voprf server to a native image ([#354](https://github.com/miracum/vfps/issues/354)) ([4dde006](https://github.com/miracum/vfps/commit/4dde006adbd17adb2ba72b7f7c7b7f2f90ed102a))

## [1.19.3](https://github.com/miracum/vfps/compare/v1.19.2...v1.19.3) (2026-09-21)


### Bug Fixes

* keep values without a pseudonym instead of blanking them ([#351](https://github.com/miracum/vfps/issues/351)) ([d9d9ae5](https://github.com/miracum/vfps/commit/d9d9ae5c05b0cfc411847b5dd0812ae42f3caf8c))

## [1.19.2](https://github.com/miracum/vfps/compare/v1.19.1...v1.19.2) (2026-09-21)


### Bug Fixes

* drop unneeded metrics guard with dedicated httplistener ([#348](https://github.com/miracum/vfps/issues/348)) ([55c001c](https://github.com/miracum/vfps/commit/55c001c50b0778d83d7b58b34ea8cfbf0ae5106e))
* stuck csv processing after js interop expired ([#350](https://github.com/miracum/vfps/issues/350)) ([5360768](https://github.com/miracum/vfps/commit/5360768280b7e1b2983581797d32e400b13690cf))

## [1.19.1](https://github.com/miracum/vfps/compare/v1.19.0...v1.19.1) (2026-09-20)


### Miscellaneous Chores

* added fuzz testing and updated docs ([#342](https://github.com/miracum/vfps/issues/342)) ([d383b6c](https://github.com/miracum/vfps/commit/d383b6c7c948a2a0d507370a028ea3e886d58599))
* **deps:** update all non-major dependencies ([#344](https://github.com/miracum/vfps/issues/344)) ([b5e35f0](https://github.com/miracum/vfps/commit/b5e35f08a120ae7e95a573379bb885379c83873b))
* **deps:** update dependency ubuntu to v26 ([#346](https://github.com/miracum/vfps/issues/346)) ([c3cb254](https://github.com/miracum/vfps/commit/c3cb254a0f0c4ac1d751d6f50c06beea551933a1))
* **deps:** update github-actions ([#345](https://github.com/miracum/vfps/issues/345)) ([f870fce](https://github.com/miracum/vfps/commit/f870fce99519ca0b03cc9b8b8e0dba70bfe66e8b))


### CI/CD

* create issue on ha chaos test failures ([#347](https://github.com/miracum/vfps/issues/347)) ([0dc66d3](https://github.com/miracum/vfps/commit/0dc66d3b77f990a7d5716dd4bf62441ec68b506c))

## [1.19.0](https://github.com/miracum/vfps/compare/v1.18.1...v1.19.0) (2026-09-20)


### Features

* added voprf server and client ([#316](https://github.com/miracum/vfps/issues/316)) ([dd0f4af](https://github.com/miracum/vfps/commit/dd0f4af98ee014f22c4bf58cdcb9a142b1290715))


### Bug Fixes

* chart versioning for voprf chart ([#341](https://github.com/miracum/vfps/issues/341)) ([0a3090a](https://github.com/miracum/vfps/commit/0a3090acb62c5cde132ae9b17186568c41edc269))

## [1.18.1](https://github.com/miracum/vfps/compare/v1.18.0...v1.18.1) (2026-09-19)


### Bug Fixes

* added favicon and logos ([#338](https://github.com/miracum/vfps/issues/338)) ([a353d61](https://github.com/miracum/vfps/commit/a353d61ed5adf5303dc94f1bb695c7190f8d6822))

## [1.18.0](https://github.com/miracum/vfps/compare/v1.17.0...v1.18.0) (2026-09-19)


### Features

* added support for personal access tokens and service accounts ([#335](https://github.com/miracum/vfps/issues/335)) ([ecf1ab6](https://github.com/miracum/vfps/commit/ecf1ab62d2f4d6cccfb03b19a718bd3ea9ccc617))


### Miscellaneous Chores

* **deps:** upgraded blazor blueprint to v4 ([#337](https://github.com/miracum/vfps/issues/337)) ([5569977](https://github.com/miracum/vfps/commit/5569977d158445d0d9cc61872242950985b9f60d))

## [1.17.0](https://github.com/miracum/vfps/compare/v1.16.4...v1.17.0) (2026-09-18)


### Features

* **chart:** support for tls and client cert connections to cnpg ([#334](https://github.com/miracum/vfps/issues/334)) ([b683cb9](https://github.com/miracum/vfps/commit/b683cb90a03c3ceddc80a6dd15e019e81c6bb9c0))
* support for resolving pseudonyms, failing if they dont already exist ([#333](https://github.com/miracum/vfps/issues/333)) ([1e5852f](https://github.com/miracum/vfps/commit/1e5852ff7c46c7b19f0be71150cf7f113dc6fe36))


### Bug Fixes

* guard fhir and grpc api behind Authorize ([#331](https://github.com/miracum/vfps/issues/331)) ([ed5ecfd](https://github.com/miracum/vfps/commit/ed5ecfdc90229b0ce32817e1bb8d61f2b1447e0c))

## [1.16.4](https://github.com/miracum/vfps/compare/v1.16.3...v1.16.4) (2026-09-17)


### Bug Fixes

* improved CSV processing performance ([#329](https://github.com/miracum/vfps/issues/329)) ([01812c7](https://github.com/miracum/vfps/commit/01812c70c0663fee4b4f769a2c661e2733a713e7))

## [1.16.3](https://github.com/miracum/vfps/compare/v1.16.2...v1.16.3) (2026-09-16)


### Bug Fixes

* job expiration ([#327](https://github.com/miracum/vfps/issues/327)) ([d50f4fb](https://github.com/miracum/vfps/commit/d50f4fbd7397eff2e9ae0dfa019b18037d13d293))

## [1.16.2](https://github.com/miracum/vfps/compare/v1.16.1...v1.16.2) (2026-09-16)


### Bug Fixes

* more precise metrics ([#325](https://github.com/miracum/vfps/issues/325)) ([00736bd](https://github.com/miracum/vfps/commit/00736bdb57ad3a8e516b3aab4007809ffe061c11))

## [1.16.1](https://github.com/miracum/vfps/compare/v1.16.0...v1.16.1) (2026-09-16)


### Bug Fixes

* resume long-running s3 connections ([#323](https://github.com/miracum/vfps/issues/323)) ([f3598f1](https://github.com/miracum/vfps/commit/f3598f199287c28ea357f204c5f77d378fc1680a))

## [1.16.0](https://github.com/miracum/vfps/compare/v1.15.0...v1.16.0) (2026-09-16)


### Features

* impprt whole csv exports with namespace columns ([#322](https://github.com/miracum/vfps/issues/322)) ([7bb9592](https://github.com/miracum/vfps/commit/7bb95923a4a751f77c1c1b2d454253fc3355b7ea))


### Bug Fixes

* increase streaming buffer size ([#320](https://github.com/miracum/vfps/issues/320)) ([f13c4ba](https://github.com/miracum/vfps/commit/f13c4ba1a32cb88ae5e678c025e56704f771d841))

## [1.15.0](https://github.com/miracum/vfps/compare/v1.14.0...v1.15.0) (2026-09-15)


### Features

* more extensive ops metrics ([#318](https://github.com/miracum/vfps/issues/318)) ([e09df87](https://github.com/miracum/vfps/commit/e09df87525e4bda5cab8a6b8e3b1f1448f1a2eb7))
* namespace csv import and export ([#317](https://github.com/miracum/vfps/issues/317)) ([98507a2](https://github.com/miracum/vfps/commit/98507a2017f0528518a378b7e814317e78dba44f))

## [1.14.0](https://github.com/miracum/vfps/compare/v1.13.4...v1.14.0) (2026-09-14)


### Features

* data protection key encryption and cnpg tls ([#315](https://github.com/miracum/vfps/issues/315)) ([fadea00](https://github.com/miracum/vfps/commit/fadea00a3e813eae9e9f15b70d8f49965fa0c097))


### CI/CD

* added resilience workflow ([#313](https://github.com/miracum/vfps/issues/313)) ([497caaf](https://github.com/miracum/vfps/commit/497caaf850d18aae006052448455debd1f3f767d))

## [1.13.4](https://github.com/miracum/vfps/compare/v1.13.3...v1.13.4) (2026-09-12)


### Bug Fixes

* option to set the service annotations in the chart and dedicated ui service (same pod as rest) ([#311](https://github.com/miracum/vfps/issues/311)) ([8b33346](https://github.com/miracum/vfps/commit/8b3334691b345887cb2dcec5b79b3327f6a6ea2f))

## [1.13.3](https://github.com/miracum/vfps/compare/v1.13.2...v1.13.3) (2026-09-11)


### Bug Fixes

* validate csv processing by row count ([#309](https://github.com/miracum/vfps/issues/309)) ([57cfa22](https://github.com/miracum/vfps/commit/57cfa2294e355e90da3f262543206830c120dd61))

## [1.13.2](https://github.com/miracum/vfps/compare/v1.13.1...v1.13.2) (2026-09-11)


### Build

* helm chart ([#307](https://github.com/miracum/vfps/issues/307)) ([a2c4972](https://github.com/miracum/vfps/commit/a2c4972ea9ad2104dcf1398a3af7282cd323bf4c))

## [1.13.1](https://github.com/miracum/vfps/compare/v1.13.0...v1.13.1) (2026-09-10)


### Bug Fixes

* UI fixups ([#305](https://github.com/miracum/vfps/issues/305)) ([661d595](https://github.com/miracum/vfps/commit/661d59565dbc90cdaabe3ebe62473cdd900d2ea4))

## [1.13.0](https://github.com/miracum/vfps/compare/v1.12.0...v1.13.0) (2026-09-10)


### Features

* **ui:** themeing and ui updates ([#303](https://github.com/miracum/vfps/issues/303)) ([60bd2bb](https://github.com/miracum/vfps/commit/60bd2bb66f6b9fab232e9586b8d7ff632b67e18c))

## [1.12.0](https://github.com/miracum/vfps/compare/v1.11.0...v1.12.0) (2026-09-09)


### Features

* added support for multi-level namespaces ([#299](https://github.com/miracum/vfps/issues/299)) ([67d3852](https://github.com/miracum/vfps/commit/67d3852d607a35e8637ce4977446261b545cf775))
* seperate csv worker pods ([#301](https://github.com/miracum/vfps/issues/301)) ([0731329](https://github.com/miracum/vfps/commit/0731329d7b17aa1e6e271f2a8e1ff09ac9e61715))
* ui-based ACL config ([#302](https://github.com/miracum/vfps/issues/302)) ([d4b8d45](https://github.com/miracum/vfps/commit/d4b8d45e4349affd07c8190bf861df98faa460b2))


### Miscellaneous Chores

* **deps:** update all digest updates ([#290](https://github.com/miracum/vfps/issues/290)) ([5b85fc3](https://github.com/miracum/vfps/commit/5b85fc362401d889dcb0351fe547c041c05ef70b))
* **deps:** update registry.k8s.io/kubectl docker tag to v1.37.0 ([#297](https://github.com/miracum/vfps/issues/297)) ([869f8ea](https://github.com/miracum/vfps/commit/869f8eae303105a09706f02def57a92e0555ae4c))

## [1.11.0](https://github.com/miracum/vfps/compare/v1.10.2...v1.11.0) (2026-08-26)


### Features

* always show de-pseuded values in the table if permissions allow and use a complex data table with page controls ([#294](https://github.com/miracum/vfps/issues/294)) ([88b552e](https://github.com/miracum/vfps/commit/88b552eb7f51398fc898d6ba2f0bea39a772241a))
* multi psn namespaces ([#295](https://github.com/miracum/vfps/issues/295)) ([7e07980](https://github.com/miracum/vfps/commit/7e0798023dd68201b137d1acc57e8d605c128d2b))
* support for input validation ([#293](https://github.com/miracum/vfps/issues/293)) ([f6b869a](https://github.com/miracum/vfps/commit/f6b869a4c6efc47aad2355cb4fe28554561f686a))
* **ui:** localization support for DE and EN ([#289](https://github.com/miracum/vfps/issues/289)) ([aadfe84](https://github.com/miracum/vfps/commit/aadfe8466467d46b209e574921932eb834a22c81))


### Miscellaneous Chores

* **deps:** update all non-major dependencies ([#291](https://github.com/miracum/vfps/issues/291)) ([880adcc](https://github.com/miracum/vfps/commit/880adcc0c26151d994c0a2d7fce8c2370fd5e289))

## [1.10.2](https://github.com/miracum/vfps/compare/v1.10.1...v1.10.2) (2026-08-04)


### Miscellaneous Chores

* **deps:** update actions/setup-dotnet action to v6 ([#279](https://github.com/miracum/vfps/issues/279)) ([843d37e](https://github.com/miracum/vfps/commit/843d37e3fe73e1c3b39fd3e6f16ea5c6a8b49eb8))
* **deps:** update all digest updates ([#276](https://github.com/miracum/vfps/issues/276)) ([ed63cb4](https://github.com/miracum/vfps/commit/ed63cb477ffcd62a786f8ac872129830584dbf24))
* **deps:** update all non-major dependencies ([#278](https://github.com/miracum/vfps/issues/278)) ([c6fe013](https://github.com/miracum/vfps/commit/c6fe013ab49e0d5e56bb84002439a28b7c15104e))
* **deps:** update github-actions ([#277](https://github.com/miracum/vfps/issues/277)) ([b294b95](https://github.com/miracum/vfps/commit/b294b9544582f656da007a18e936a07c0d0e5f19))

## [1.10.1](https://github.com/miracum/vfps/compare/v1.10.0...v1.10.1) (2026-08-03)


### Bug Fixes

* make ignored blank values in CSV processing configurable, fix missing timezone data in container ([#274](https://github.com/miracum/vfps/issues/274)) ([5ea620b](https://github.com/miracum/vfps/commit/5ea620b788a98e9b24ebe719bc23900dc94ccb6d))

## [1.10.0](https://github.com/miracum/vfps/compare/v1.9.1...v1.10.0) (2026-08-03)


### Features

* smaller UI fixes ([#272](https://github.com/miracum/vfps/issues/272)) ([8f2f5ad](https://github.com/miracum/vfps/commit/8f2f5ad3b357f443ca3ec5f0cc4db9b644a3545e))

## [1.9.1](https://github.com/miracum/vfps/compare/v1.9.0...v1.9.1) (2026-07-27)


### Bug Fixes

* respect x-forwarded-proto headers to set the correct oidc redirect_uri ([#270](https://github.com/miracum/vfps/issues/270)) ([9b91dc4](https://github.com/miracum/vfps/commit/9b91dc4812c88b8ad3e717fb538eb608fdc25a94))

## [1.9.0](https://github.com/miracum/vfps/compare/v1.8.2...v1.9.0) (2026-07-24)


### Features

* **ui:** acl view and nicer user popover ([#268](https://github.com/miracum/vfps/issues/268)) ([af29650](https://github.com/miracum/vfps/commit/af29650a1bfe17cece4341537fbc901b84ced272))

## [1.8.2](https://github.com/miracum/vfps/compare/v1.8.1...v1.8.2) (2026-07-23)


### Bug Fixes

* auth fixes and refactors ([#267](https://github.com/miracum/vfps/issues/267)) ([312aac7](https://github.com/miracum/vfps/commit/312aac7da14ce9fb5c311ce3b466ac94904113af))
* handle job cancellations due to server shutdown/restart ([#265](https://github.com/miracum/vfps/issues/265)) ([54fc17b](https://github.com/miracum/vfps/commit/54fc17b7fe4a471803fa24f07da9a0066362a3ea))

## [1.8.1](https://github.com/miracum/vfps/compare/v1.8.0...v1.8.1) (2026-07-23)


### Bug Fixes

* **ui:** improve ui display for job labels and badges ([#263](https://github.com/miracum/vfps/issues/263)) ([ee1c3a8](https://github.com/miracum/vfps/commit/ee1c3a885f662c15ff4c02ea7a2fb70b9b2c6911))

## [1.8.0](https://github.com/miracum/vfps/compare/v1.7.0...v1.8.0) (2026-07-23)


### Features

* **ui:** version footer and job clearing and display fixes ([#261](https://github.com/miracum/vfps/issues/261)) ([32dc1de](https://github.com/miracum/vfps/commit/32dc1deb908327d7c863c6d4e3d62c85e1f12b31))

## [1.7.0](https://github.com/miracum/vfps/compare/v1.6.1...v1.7.0) (2026-07-23)


### Features

* **ui:** show throughput in CSV jobs ([#260](https://github.com/miracum/vfps/issues/260)) ([2cca303](https://github.com/miracum/vfps/commit/2cca3039a8e5d4f8f18874f4d8194da98f365ae4))


### CI/CD

* fix ci on pushes to master ([#258](https://github.com/miracum/vfps/issues/258)) ([2833c48](https://github.com/miracum/vfps/commit/2833c4835bf087a5bab9cc0bb934e03f5c045b57))

## [1.6.1](https://github.com/miracum/vfps/compare/v1.6.0...v1.6.1) (2026-07-22)


### Bug Fixes

* handle longer postgres fail(over) and show the source csv in the UI ([#256](https://github.com/miracum/vfps/issues/256)) ([a7b4143](https://github.com/miracum/vfps/commit/a7b41432dcca32d188f6c44f76022ca488bd8814))

## [1.6.0](https://github.com/miracum/vfps/compare/v1.5.0...v1.6.0) (2026-07-22)


### Features

* batch upserts ([#255](https://github.com/miracum/vfps/issues/255)) ([7d0d2d6](https://github.com/miracum/vfps/commit/7d0d2d6dffc43cc4c5babdf7a3495e4120c19053))
* display bad csv data in the UI during processing ([#253](https://github.com/miracum/vfps/issues/253)) ([b142e2c](https://github.com/miracum/vfps/commit/b142e2cd948a1a220b5834c20e84bea0d8fffde5))

## [1.5.0](https://github.com/miracum/vfps/compare/v1.4.4...v1.5.0) (2026-07-21)


### Features

* allow deleting namespaces via the UI ([#250](https://github.com/miracum/vfps/issues/250)) ([5b47b4b](https://github.com/miracum/vfps/commit/5b47b4b162fa9a217de14f06e1ecd8f8479015d4))

## [1.4.4](https://github.com/miracum/vfps/compare/v1.4.3...v1.4.4) (2026-07-21)


### Bug Fixes

* set CORS policy on CSV upload bucket ([#249](https://github.com/miracum/vfps/issues/249)) ([2d6cbfd](https://github.com/miracum/vfps/commit/2d6cbfdd88aafa25041f4ae53264229ae3baa5b3))


### Miscellaneous Chores

* **deps:** update arduino/setup-task action to v3 ([#246](https://github.com/miracum/vfps/issues/246)) ([81fdab4](https://github.com/miracum/vfps/commit/81fdab421a13dde09586b2605cc384f811066297))
* **deps:** update github-actions ([#245](https://github.com/miracum/vfps/issues/245)) ([08c4ffd](https://github.com/miracum/vfps/commit/08c4ffd32cbc04464744ad99a17e2881763c6972))
* **deps:** update mcr.microsoft.com/dotnet/aspnet docker tag to v10.0.10 ([#248](https://github.com/miracum/vfps/issues/248)) ([21bb35d](https://github.com/miracum/vfps/commit/21bb35d1b893613d35c0258f515255eb42e9b7ed))

## [1.4.3](https://github.com/miracum/vfps/compare/v1.4.2...v1.4.3) (2026-07-13)


### Miscellaneous Chores

* **deps:** pin dependencies ([#238](https://github.com/miracum/vfps/issues/238)) ([f5765aa](https://github.com/miracum/vfps/commit/f5765aa0a182f9629da3f12656ed91d33471f7af))
* **deps:** update actions/setup-dotnet action to v5.4.0 ([#240](https://github.com/miracum/vfps/issues/240)) ([4427fb8](https://github.com/miracum/vfps/commit/4427fb8bb928e554d43335891cda4848047cddbf))
* **deps:** update all digest updates ([#239](https://github.com/miracum/vfps/issues/239)) ([0927244](https://github.com/miracum/vfps/commit/09272449b936ca168ed08e336192c0d5abcc5289))
* **deps:** update all non-major dependencies ([#241](https://github.com/miracum/vfps/issues/241)) ([dd7abd0](https://github.com/miracum/vfps/commit/dd7abd09cee494cd81d0ea15f24b479f25b5d4a6))
* **deps:** update docker.io/library/ubuntu docker tag to v26 ([#242](https://github.com/miracum/vfps/issues/242)) ([2c855ff](https://github.com/miracum/vfps/commit/2c855ffab499412b1fad29c6f627fb7e605fe3ae))
* **deps:** update github-actions ([#243](https://github.com/miracum/vfps/issues/243)) ([b939568](https://github.com/miracum/vfps/commit/b939568c658214dad28619345d5971783309a224))

## [1.4.2](https://github.com/miracum/vfps/compare/v1.4.1...v1.4.2) (2026-07-13)


### Miscellaneous Chores

* **deps:** upgrade to new dotnet test framework ([#235](https://github.com/miracum/vfps/issues/235)) ([535533e](https://github.com/miracum/vfps/commit/535533ec2884dfbbc35bca4a70569684d79d4783))

## [1.4.1](https://github.com/miracum/vfps/compare/v1.4.0...v1.4.1) (2026-07-13)


### CI/CD

* mq support and AwesomeAssertions ([#232](https://github.com/miracum/vfps/issues/232)) ([8759233](https://github.com/miracum/vfps/commit/875923322e2623da04e50192157859dac5224391))

## [1.4.0](https://github.com/miracum/vfps/compare/v1.3.8...v1.4.0) (2026-07-13)


### Features

* added a web ui ([#228](https://github.com/miracum/vfps/issues/228)) ([effd950](https://github.com/miracum/vfps/commit/effd95023b8867b191084db72dcfd11952e710e6))


### Bug Fixes

* update vfps image reference in compose.yaml ([#231](https://github.com/miracum/vfps/issues/231)) ([de159a9](https://github.com/miracum/vfps/commit/de159a98ceed4392e49474f2814a7d88daf915f8))


### CI/CD

* drop grype ([c522059](https://github.com/miracum/vfps/commit/c522059c8bcafab13a12c91371b8db84f4eb9c0d))

## [1.3.8](https://github.com/miracum/vfps/compare/v1.3.7...v1.3.8) (2026-07-13)


### Miscellaneous Chores

* **deps:** update dependency opentelemetry.exporter.opentelemetryprotocol to 1.15.3 [security] ([#223](https://github.com/miracum/vfps/issues/223)) ([7c806a4](https://github.com/miracum/vfps/commit/7c806a43e4b1c013f654b9561080e81ba589f24c))
* **deps:** update github-actions ([#229](https://github.com/miracum/vfps/issues/229)) ([bf00efb](https://github.com/miracum/vfps/commit/bf00efb1f2f483b98f080ea2bde22aa0e966be8f))

## [1.3.7](https://github.com/miracum/vfps/compare/v1.3.6...v1.3.7) (2026-03-14)


### Miscellaneous Chores

* **deps:** dependency maintenance ([#217](https://github.com/miracum/vfps/issues/217)) ([308d1f0](https://github.com/miracum/vfps/commit/308d1f027f47f2b0d636413243870d825bb89c9c))
* **deps:** update all digest updates ([#188](https://github.com/miracum/vfps/issues/188)) ([dd6e6ab](https://github.com/miracum/vfps/commit/dd6e6ab739b6d82f1776abb66da05fe9e115897a))
* **deps:** update all digest updates ([#191](https://github.com/miracum/vfps/issues/191)) ([662b9ab](https://github.com/miracum/vfps/commit/662b9ab27e85aa311b77d36ad1fa5ae299d486ab))
* **deps:** update all digest updates ([#194](https://github.com/miracum/vfps/issues/194)) ([aeb8999](https://github.com/miracum/vfps/commit/aeb89998fe4a1d6c14843f3d87faa27fcd86600c))
* **deps:** update all digest updates ([#203](https://github.com/miracum/vfps/issues/203)) ([6a5fc0b](https://github.com/miracum/vfps/commit/6a5fc0b043e34caa1f1b3eb6584c7859ebb448b8))
* **deps:** update all non-major dependencies ([#182](https://github.com/miracum/vfps/issues/182)) ([7e23ad3](https://github.com/miracum/vfps/commit/7e23ad3642e5016b3b756105729835b2b2042300))
* **deps:** update all non-major dependencies ([#185](https://github.com/miracum/vfps/issues/185)) ([74fefde](https://github.com/miracum/vfps/commit/74fefde8c231d873365aa31d61820d3b963d3835))
* **deps:** update all non-major dependencies ([#193](https://github.com/miracum/vfps/issues/193)) ([7c3ec75](https://github.com/miracum/vfps/commit/7c3ec75e673544d34e4081d502a96905373dc246))
* **deps:** update all non-major dependencies ([#196](https://github.com/miracum/vfps/issues/196)) ([35ba343](https://github.com/miracum/vfps/commit/35ba3431d9e91d064d03869a2defb115df5c8205))
* **deps:** update all non-major dependencies ([#199](https://github.com/miracum/vfps/issues/199)) ([8cb5ec0](https://github.com/miracum/vfps/commit/8cb5ec04382d1834a2e2b9c993ff0083ebe8395e))
* **deps:** update all non-major dependencies ([#204](https://github.com/miracum/vfps/issues/204)) ([39ba206](https://github.com/miracum/vfps/commit/39ba2061f0d07ec4b5f6704737f4340b31300d11))
* **deps:** update all non-major dependencies ([#219](https://github.com/miracum/vfps/issues/219)) ([8c849b6](https://github.com/miracum/vfps/commit/8c849b64aa178944289f5ab7a48f34f6bcaacbf7))
* **deps:** update dependency coverlet.collector to v8 ([#220](https://github.com/miracum/vfps/issues/220)) ([299f961](https://github.com/miracum/vfps/commit/299f9610dade9dfc29a48a0e888f18ed5a3bdf6f))
* **deps:** update dependency coverlet.msbuild to v8 ([#221](https://github.com/miracum/vfps/issues/221)) ([6ffba6d](https://github.com/miracum/vfps/commit/6ffba6da49c1e0d0211e53e32d1d7ab25a7de34a))
* **deps:** update dependency csharpier to v1 ([#189](https://github.com/miracum/vfps/issues/189)) ([421ae5e](https://github.com/miracum/vfps/commit/421ae5ee565ed2a7f34e7ec022f4d95800b08ab6))
* **deps:** update dependency hl7.fhir.r4 to v6 ([#205](https://github.com/miracum/vfps/issues/205)) ([a765d79](https://github.com/miracum/vfps/commit/a765d793493db85fe3aa509c7a911d6a45126ebb))
* **deps:** update dependency microsoft.net.test.sdk to v18 ([#206](https://github.com/miracum/vfps/issues/206)) ([c1c7766](https://github.com/miracum/vfps/commit/c1c7766985fe8ca2bad2db74616e7625644e389f))
* **deps:** update dependency nbomber to v6 ([#187](https://github.com/miracum/vfps/issues/187)) ([2f96ec8](https://github.com/miracum/vfps/commit/2f96ec86a02aea7c3e554196ef060448419aef93))
* **deps:** update docker.io/library/postgres docker tag to v18 ([#201](https://github.com/miracum/vfps/issues/201)) ([0af595a](https://github.com/miracum/vfps/commit/0af595aa0fdac40eee2137d99cef068d78c2faa3))
* **deps:** update docker.io/library/ubuntu:24.04 docker digest to 7229784 ([#179](https://github.com/miracum/vfps/issues/179)) ([175f215](https://github.com/miracum/vfps/commit/175f2156faa75b1df214bd1b106b67a48f6abc97))
* **deps:** update docker.io/library/ubuntu:24.04 docker digest to 728785b ([#198](https://github.com/miracum/vfps/issues/198)) ([f862ddf](https://github.com/miracum/vfps/commit/f862ddf5ca677057281b89e719ecddc72056507b))
* **deps:** update docker.io/library/ubuntu:24.04 docker digest to cd1dba6 ([#214](https://github.com/miracum/vfps/issues/214)) ([0143422](https://github.com/miracum/vfps/commit/01434223283002ee65d430aeb514f87cfdfb06c9))
* **deps:** update docker.io/library/ubuntu:24.04 docker digest to d1e2e92 ([#218](https://github.com/miracum/vfps/issues/218)) ([61aea83](https://github.com/miracum/vfps/commit/61aea8334a64059dcafbaf9a02fcb4b429bf3b7e))
* **deps:** update github-actions ([#181](https://github.com/miracum/vfps/issues/181)) ([afb44d3](https://github.com/miracum/vfps/commit/afb44d3a078e25da804935f3039c14eb59ba4d44))
* **deps:** update github-actions ([#186](https://github.com/miracum/vfps/issues/186)) ([8ff6cdc](https://github.com/miracum/vfps/commit/8ff6cdc4fd9dd7275ea36c65c423fedd0dce976d))
* **deps:** update github-actions ([#192](https://github.com/miracum/vfps/issues/192)) ([7a1cfc7](https://github.com/miracum/vfps/commit/7a1cfc7b02c399c59ef465ce591b570e2b8f0df3))
* **deps:** update github-actions ([#195](https://github.com/miracum/vfps/issues/195)) ([0bd6224](https://github.com/miracum/vfps/commit/0bd6224c196449a6219f70d582a8cf46f864e336))
* **deps:** update github-actions ([#200](https://github.com/miracum/vfps/issues/200)) ([33c80b4](https://github.com/miracum/vfps/commit/33c80b4b57268e7aa28ca440664339e134b07eef))
* **deps:** update github-actions ([#202](https://github.com/miracum/vfps/issues/202)) ([79edf4e](https://github.com/miracum/vfps/commit/79edf4e67e9bc28b7d2e0cb19ce7c930925510b2))
* **deps:** update github-actions ([#207](https://github.com/miracum/vfps/issues/207)) ([47a03a4](https://github.com/miracum/vfps/commit/47a03a4ca9083461aa6b99c9539a633ad8f6a072))
* **deps:** update github-actions ([#208](https://github.com/miracum/vfps/issues/208)) ([336656c](https://github.com/miracum/vfps/commit/336656c95b2632b8aa215c9260f587c364c4ce64))
* **deps:** update github-actions ([#209](https://github.com/miracum/vfps/issues/209)) ([4f2c3b1](https://github.com/miracum/vfps/commit/4f2c3b1ea18c52183ed7f5ae6b638814780190d0))
* **deps:** update github-actions ([#222](https://github.com/miracum/vfps/issues/222)) ([78d4e54](https://github.com/miracum/vfps/commit/78d4e54dff0012abc3b6a2179a0b70d443048aca))


### CI/CD

* bump on chore ([9e6460d](https://github.com/miracum/vfps/commit/9e6460d8e995cdb364c6f6faf79980f54c979860))
* zizmor lints ([cf3d5e0](https://github.com/miracum/vfps/commit/cf3d5e087df175008dfbb52db12bafb87b24e825))

## [1.3.6](https://github.com/miracum/vfps/compare/v1.3.5...v1.3.6) (2025-01-26)


### Bug Fixes

* namespace repository find async & refactor+reformat ([#176](https://github.com/miracum/vfps/issues/176)) ([93a2a7b](https://github.com/miracum/vfps/commit/93a2a7bbdd08589b4a22f4565053d4f4f8fc7d29))

## [1.3.5](https://github.com/miracum/vfps/compare/v1.3.4...v1.3.5) (2024-04-01)


### Miscellaneous Chores

* **deps:** update all non-major dependencies ([#131](https://github.com/miracum/vfps/issues/131)) ([69263ec](https://github.com/miracum/vfps/commit/69263ec54837023da150d779b279ab1c4ac0ad56))
* **deps:** update docker.io/library/postgres:16.2 docker digest to 6b841c8 ([#128](https://github.com/miracum/vfps/issues/128)) ([577f5b8](https://github.com/miracum/vfps/commit/577f5b8b912ab440d125c9e581dc4e693b2937c0))
* **deps:** update docker.io/library/ubuntu:24.04 docker digest to 723ad80 ([#129](https://github.com/miracum/vfps/issues/129)) ([1b3a051](https://github.com/miracum/vfps/commit/1b3a0518a4597e759a3324b4ea11f10ebe5889e4))
* **deps:** update github-actions ([#130](https://github.com/miracum/vfps/issues/130)) ([d1dabcb](https://github.com/miracum/vfps/commit/d1dabcb08d07b88c2c2042d1ba057e5b065da499))

## [1.3.4](https://github.com/miracum/vfps/compare/v1.3.3...v1.3.4) (2024-03-02)


### Miscellaneous Chores

* **deps:** update all non-major dependencies ([#104](https://github.com/miracum/vfps/issues/104)) ([5720db0](https://github.com/miracum/vfps/commit/5720db0e9f653d645ef51bb77868bde32788e16b))
* **deps:** update all non-major dependencies ([#109](https://github.com/miracum/vfps/issues/109)) ([dfcfba7](https://github.com/miracum/vfps/commit/dfcfba76f214540bbfa576b60128706128f16f42))
* **deps:** update all non-major dependencies ([#113](https://github.com/miracum/vfps/issues/113)) ([3c3196e](https://github.com/miracum/vfps/commit/3c3196e9ee69cb89bde854a91041ee2c3d12776f))
* **deps:** update all non-major dependencies ([#117](https://github.com/miracum/vfps/issues/117)) ([8c7ba49](https://github.com/miracum/vfps/commit/8c7ba490731384ea2808925996dad1bdf0edff28))
* **deps:** update all non-major dependencies ([#123](https://github.com/miracum/vfps/issues/123)) ([aa1198c](https://github.com/miracum/vfps/commit/aa1198c3b9273c1b6ee89a8549f638d9aaa1e833))
* **deps:** update dependency npgsql.entityframeworkcore.postgresql to v8.0.2 ([#121](https://github.com/miracum/vfps/issues/121)) ([36a6efc](https://github.com/miracum/vfps/commit/36a6efcdfb0dba687303ce5a0967bfed82fdc076))
* **deps:** update docker.io/bitnami/kubectl:1.29.1 docker digest to 3d847b5 ([#110](https://github.com/miracum/vfps/issues/110)) ([6c4c27b](https://github.com/miracum/vfps/commit/6c4c27b769bcadbfec2eb980299c289589db60af))
* **deps:** update docker.io/bitnami/kubectl:1.29.1 docker digest to 87c0bcb ([#112](https://github.com/miracum/vfps/issues/112)) ([ac2534c](https://github.com/miracum/vfps/commit/ac2534cd3af16aeca1f019c3fa6a8027ec7c415b))
* **deps:** update docker.io/bitnami/kubectl:1.29.1 docker digest to d4d8de1 ([#105](https://github.com/miracum/vfps/issues/105)) ([fba7ad1](https://github.com/miracum/vfps/commit/fba7ad1d676a23a0190690587cddbc3b381efba9))
* **deps:** update docker.io/bitnami/kubectl:1.29.2 docker digest to fed3fcb ([#122](https://github.com/miracum/vfps/issues/122)) ([ae090e5](https://github.com/miracum/vfps/commit/ae090e5ab3967c4caf0d2fbf04ca033caee661f7))
* **deps:** update docker.io/library/postgres:16.1 docker digest to 09f23e0 ([#106](https://github.com/miracum/vfps/issues/106)) ([d4fb0e0](https://github.com/miracum/vfps/commit/d4fb0e03d8ce02dbc45a805213d360b03803f164))
* **deps:** update docker.io/library/postgres:16.2 docker digest to 1bd17d3 ([#118](https://github.com/miracum/vfps/issues/118)) ([2952a26](https://github.com/miracum/vfps/commit/2952a26ddd72a39ba25716a541bd75c5a05348fe))
* **deps:** update docker.io/library/postgres:16.2 docker digest to 2e889c2 ([#115](https://github.com/miracum/vfps/issues/115)) ([0d56bf1](https://github.com/miracum/vfps/commit/0d56bf13e5ca311d765ee0565b6ee3ec28caa5fa))
* **deps:** update docker.io/library/postgres:16.2 docker digest to f58300a ([#124](https://github.com/miracum/vfps/issues/124)) ([49ee9eb](https://github.com/miracum/vfps/commit/49ee9eb926857de631868f53740a2bdec56dacf4))
* **deps:** update docker.io/library/ubuntu:24.04 docker digest to ff0b513 ([#120](https://github.com/miracum/vfps/issues/120)) ([2468ee2](https://github.com/miracum/vfps/commit/2468ee205734cd88c66744019911c716404c3141))
* **deps:** update github-actions ([#114](https://github.com/miracum/vfps/issues/114)) ([f3252ea](https://github.com/miracum/vfps/commit/f3252eac15417ec8ebfa7479a931e214aaed9f89))
* **deps:** update github-actions ([#126](https://github.com/miracum/vfps/issues/126)) ([2d75610](https://github.com/miracum/vfps/commit/2d756105848eeed49e0d407f5f722023f086e1c8))
* **deps:** update github-actions ([#94](https://github.com/miracum/vfps/issues/94)) ([f63825a](https://github.com/miracum/vfps/commit/f63825ac0841db348820cba7b4e668b4a8ec7cdf))
* **deps:** update github-actions (major) ([#91](https://github.com/miracum/vfps/issues/91)) ([3ab6a75](https://github.com/miracum/vfps/commit/3ab6a758c3a49d9bb0c7bd15083878733a9f7490))
* **deps:** update github/codeql-action action to v2.24.3 ([#119](https://github.com/miracum/vfps/issues/119)) ([43868e1](https://github.com/miracum/vfps/commit/43868e11307519df497bedcfe116d1efd5303d19))
* **deps:** update helm/kind-action action to v1.9.0 ([#111](https://github.com/miracum/vfps/issues/111)) ([a22c741](https://github.com/miracum/vfps/commit/a22c741669195915045ed57703dff7d5d74a9d94))
* **deps:** update mcr.microsoft.com/dotnet/sdk:8.0.101-jammy docker digest to 094a909 ([#103](https://github.com/miracum/vfps/issues/103)) ([178d7ce](https://github.com/miracum/vfps/commit/178d7ce62021851314e3007958a1f3aa96cd7663))
* **deps:** update mcr.microsoft.com/dotnet/sdk:8.0.201-jammy docker digest to 9aacef9 ([#125](https://github.com/miracum/vfps/issues/125)) ([749ed97](https://github.com/miracum/vfps/commit/749ed97e69002156ac426b49ae3d5b011d675701))

## [1.3.3](https://github.com/miracum/vfps/compare/v1.3.2...v1.3.3) (2024-02-02)


### Documentation

* remove `--source-branch` flag from slsa-verifier ([d992e66](https://github.com/miracum/vfps/commit/d992e66fef6537f6fafb1bfedb7d0c4bcfcb34b5))


### Miscellaneous Chores

* **deps:** update all non-major dependencies ([#84](https://github.com/miracum/vfps/issues/84)) ([4bb7dc0](https://github.com/miracum/vfps/commit/4bb7dc0f3949764dea5390a909b55fd00a605c0f))
* **deps:** update all non-major dependencies ([#95](https://github.com/miracum/vfps/issues/95)) ([4d6297f](https://github.com/miracum/vfps/commit/4d6297f9c0f8bdd3a103022eac62abe4f84cf1ee))
* **deps:** update dependency entityframeworkcore.exceptions.postgresql to v8 ([#86](https://github.com/miracum/vfps/issues/86)) ([4772311](https://github.com/miracum/vfps/commit/4772311f2f600e4f44ed3b8f27524827a4a14690))
* **deps:** update dependency entityframeworkcore.exceptions.sqlite to v8 ([#89](https://github.com/miracum/vfps/issues/89)) ([ac2306c](https://github.com/miracum/vfps/commit/ac2306ce4040b44f07719136a97a78867a91f1a5))
* **deps:** update docker.io/bitnami/kubectl:1.29.1 docker digest to 364490f ([#101](https://github.com/miracum/vfps/issues/101)) ([3f37d94](https://github.com/miracum/vfps/commit/3f37d94e058d0b6b9f3ddddca29fb3a5be224e5d))
* **deps:** update docker.io/library/postgres:16.1 docker digest to 00b71c4 ([#93](https://github.com/miracum/vfps/issues/93)) ([6bcf81f](https://github.com/miracum/vfps/commit/6bcf81f80c3e68a0fde58b40dd6aec6f5c6e62ee))
* **deps:** update docker.io/library/postgres:16.1 docker digest to 4d1b17a ([#99](https://github.com/miracum/vfps/issues/99)) ([11cb273](https://github.com/miracum/vfps/commit/11cb273a37dc7e7ae6efde2d6ac84b6ad3649b8d))
* **deps:** update docker.io/library/postgres:16.1 docker digest to a7a6f58 ([#98](https://github.com/miracum/vfps/issues/98)) ([94d3120](https://github.com/miracum/vfps/commit/94d3120321bbadff1d1e0e7145896f79e0cd122b))
* **deps:** update docker.io/library/ubuntu docker tag to v24 ([#90](https://github.com/miracum/vfps/issues/90)) ([50a3a65](https://github.com/miracum/vfps/commit/50a3a657bd66bcb91c313c4828e9f695d3a7e690))
* **deps:** update docker.io/library/ubuntu:24.04 docker digest to 36fa0c7 ([#100](https://github.com/miracum/vfps/issues/100)) ([fe2c6d1](https://github.com/miracum/vfps/commit/fe2c6d1ec928261c046d6a64bbbe62c98f40ad62))
* **deps:** update docker.io/library/ubuntu:24.04 docker digest to 50cb325 ([#96](https://github.com/miracum/vfps/issues/96)) ([4a28a06](https://github.com/miracum/vfps/commit/4a28a06d9db24fb822df5d9c1f59e145d9f936f7))
* **deps:** update github-actions ([#85](https://github.com/miracum/vfps/issues/85)) ([96a70d7](https://github.com/miracum/vfps/commit/96a70d726e98c6bc73fec59e8703a7f35a2aa5dc))
* **deps:** update mcr.microsoft.com/dotnet/sdk:8.0.101-jammy docker digest to 4f63cff ([#97](https://github.com/miracum/vfps/issues/97)) ([d6b6353](https://github.com/miracum/vfps/commit/d6b6353afe8133bd171e26751f37057270efc4d3))
* **deps:** update miracum/.github action to v1.5.3 ([#92](https://github.com/miracum/vfps/issues/92)) ([5b332a0](https://github.com/miracum/vfps/commit/5b332a0274fcc10f232a9f2ba5d68dfe851b1f21))


### CI/CD

* mixed actions updates ([#102](https://github.com/miracum/vfps/issues/102)) ([e80ab02](https://github.com/miracum/vfps/commit/e80ab02fbc51b08126543ea86dd5f041f83af459))

## [1.3.2](https://github.com/miracum/vfps/compare/v1.3.1...v1.3.2) (2023-12-09)


### Miscellaneous Chores

* **deps:** pin docker/dockerfile docker tag to 9ba7531 ([#78](https://github.com/miracum/vfps/issues/78)) ([b0eda55](https://github.com/miracum/vfps/commit/b0eda55a4ce8d07fa527a18e575c393589c78420))
* **deps:** update all non-major dependencies ([#70](https://github.com/miracum/vfps/issues/70)) ([271e9c8](https://github.com/miracum/vfps/commit/271e9c892d95a2a3e9050b269253317232cb75f9))
* **deps:** update all non-major dependencies ([#76](https://github.com/miracum/vfps/issues/76)) ([4483a87](https://github.com/miracum/vfps/commit/4483a8705a03b3320ca40d54fb905d21603a7f95))
* **deps:** update docker.io/bitnami/kubectl:1.28.2 docker digest to 0dadb8b ([#79](https://github.com/miracum/vfps/issues/79)) ([bae5e7f](https://github.com/miracum/vfps/commit/bae5e7f182839983a1598fa037f6d3f34af3d46e))
* **deps:** update docker.io/library/postgres:16.0 docker digest to a80d0c1 ([#80](https://github.com/miracum/vfps/issues/80)) ([c4a9535](https://github.com/miracum/vfps/commit/c4a9535edb1241eee8c2e446d7976fc32732ad20))
* **deps:** update docker.io/library/ubuntu:22.04 docker digest to 8eab65d ([#81](https://github.com/miracum/vfps/issues/81)) ([cbb05a6](https://github.com/miracum/vfps/commit/cbb05a6645a2b914734ac2dc7b8236519d05dd29))
* **deps:** update github-actions ([#71](https://github.com/miracum/vfps/issues/71)) ([ba981ad](https://github.com/miracum/vfps/commit/ba981ada94a3ef68c54e2afbddaaa04d709ffd11))
* **deps:** update github-actions ([#77](https://github.com/miracum/vfps/issues/77)) ([e7bc20c](https://github.com/miracum/vfps/commit/e7bc20c42156a0497b49cbce15c9c5edb096f7a8))
* **deps:** updated to .NET 8 LTS and dep maintenance ([#82](https://github.com/miracum/vfps/issues/82)) ([a95f6be](https://github.com/miracum/vfps/commit/a95f6be1353436255e1fe1a3e5072fbc28c17963))

## [1.3.1](https://github.com/miracum/vfps/compare/v1.3.0...v1.3.1) (2023-10-04)


### Miscellaneous Chores

* **deps:** update all non-major dependencies ([#65](https://github.com/miracum/vfps/issues/65)) ([9fe24cc](https://github.com/miracum/vfps/commit/9fe24cc876c167ae8fc51f37a11189d5a3d9654f))
* **deps:** update container-images ([#66](https://github.com/miracum/vfps/issues/66)) ([5107364](https://github.com/miracum/vfps/commit/510736461a4012077f3a7e7e1baa2f0897af782f))
* **deps:** update dependency coverlet.collector to v6 ([#68](https://github.com/miracum/vfps/issues/68)) ([fb315cf](https://github.com/miracum/vfps/commit/fb315cf16086e32d41b3ab5156fb1d1c4d994e59))
* **deps:** update github-actions ([#67](https://github.com/miracum/vfps/issues/67)) ([5f51f70](https://github.com/miracum/vfps/commit/5f51f705d5675c6f6b8889ad929d1fbc16fd1e73))
* **deps:** updated all dependencies and fixed megalinter workflow ([#74](https://github.com/miracum/vfps/issues/74)) ([865d36d](https://github.com/miracum/vfps/commit/865d36dc0443e1d0a9e126193cc55e5afdfae836))


### CI/CD

* fix trivy action in ci.yaml ([#64](https://github.com/miracum/vfps/issues/64)) ([ec70bb7](https://github.com/miracum/vfps/commit/ec70bb77ab7df9130be359bdaa009a025dcecd04))
* fixed nightly chaos workflow ([#63](https://github.com/miracum/vfps/issues/63)) ([bd6543d](https://github.com/miracum/vfps/commit/bd6543da8ca0b7609cfe91c71a4eaf4c04f97dec))
* update trivy.yaml ([468f602](https://github.com/miracum/vfps/commit/468f6027396fc55b313bf4e815c344cd4df2b71d))

## [1.3.0](https://github.com/miracum/vfps/compare/v1.2.0...v1.3.0) (2023-06-28)


### Features

* added uuid4 pseudonym generator ([#62](https://github.com/miracum/vfps/issues/62)) ([2f856da](https://github.com/miracum/vfps/commit/2f856daab200c78120f7550a9132787fb9a25820))


### CI/CD

* fixed iter8 action error ([#61](https://github.com/miracum/vfps/issues/61)) ([42d334a](https://github.com/miracum/vfps/commit/42d334a033397d3847895d1027e3de5227be28e2))


### Miscellaneous Chores

* **deps:** update all non-major dependencies ([#54](https://github.com/miracum/vfps/issues/54)) ([2e5cbf6](https://github.com/miracum/vfps/commit/2e5cbf6404d4b4d4e95d19a755474c6066f2a729))
* **deps:** update all non-major dependencies ([#57](https://github.com/miracum/vfps/issues/57)) ([7a2d109](https://github.com/miracum/vfps/commit/7a2d10975fa8c67af2cd7d9d7519fa21072d40ce))
* **deps:** update all non-major dependencies ([#60](https://github.com/miracum/vfps/issues/60)) ([d8e9b02](https://github.com/miracum/vfps/commit/d8e9b02f33b4f88fd8d2d2985c71bc522cdd73c1))
* **deps:** update container-images ([#55](https://github.com/miracum/vfps/issues/55)) ([e1052fd](https://github.com/miracum/vfps/commit/e1052fd6a2a0529efd3b1eeba0121f939c13c60a))
* **deps:** update container-images ([#58](https://github.com/miracum/vfps/issues/58)) ([4ae923d](https://github.com/miracum/vfps/commit/4ae923df885e2676448a57a8c14fbe8654d80bd6))
* **deps:** update container-images ([#59](https://github.com/miracum/vfps/issues/59)) ([f0426bf](https://github.com/miracum/vfps/commit/f0426bf366bf481677beb8c8a76462a5d288dc19))

## [1.2.0](https://github.com/miracum/vfps/compare/v1.1.3...v1.2.0) (2023-03-26)


### Features

* declaratively create namespaces at startup via config ([#52](https://github.com/miracum/vfps/issues/52)) ([2e684ca](https://github.com/miracum/vfps/commit/2e684cab1621f17c447d8c4827c0531f8ad7bb10))


### Miscellaneous Chores

* **deps:** update docker.io/bitnami/kubectl:1.24.8 docker digest to 9c1bd1f ([#48](https://github.com/miracum/vfps/issues/48)) ([778e92e](https://github.com/miracum/vfps/commit/778e92e1186894590a1f748f2f4603a8adc9152c))
* **deps:** update docker.io/library/postgres:15.1 docker digest to 026a193 ([#49](https://github.com/miracum/vfps/issues/49)) ([c52ab22](https://github.com/miracum/vfps/commit/c52ab2246bd59cec6eb7929be2b9705407e07fd7))

## [1.1.3](https://github.com/miracum/vfps/compare/v1.1.2...v1.1.3) (2022-12-07)


### Documentation

* added security.md ([ccb7f55](https://github.com/miracum/vfps/commit/ccb7f557a3100bd1e2c8a7ddc53002e8c45191d8))

## [1.1.2](https://github.com/miracum/vfps/compare/v1.1.1...v1.1.2) (2022-12-03)


### CI/CD

* fixed chaos workflow and digest-pinned iter8 action ([#42](https://github.com/miracum/vfps/issues/42)) ([89f2f7e](https://github.com/miracum/vfps/commit/89f2f7e7cc457d4ae6db6780eb29664093cecb6e))
* stress test refactor and slsa3 compliance ([#44](https://github.com/miracum/vfps/issues/44)) ([d1ba420](https://github.com/miracum/vfps/commit/d1ba4208ed79bb53567433d2bf070986b08d4216))

## [1.1.1](https://github.com/miracum/vfps/compare/v1.1.0...v1.1.1) (2022-11-29)


### Bug Fixes

* possible null value exception ([ba9fb86](https://github.com/miracum/vfps/commit/ba9fb86edf8fc26503b42553c15f6436b0e229dd))


### Miscellaneous Chores

* added vscode run files ([ba9fb86](https://github.com/miracum/vfps/commit/ba9fb86edf8fc26503b42553c15f6436b0e229dd))
* updated image tag in docker-compose via release-please ([ba9fb86](https://github.com/miracum/vfps/commit/ba9fb86edf8fc26503b42553c15f6436b0e229dd))
* use common config for renovate ([ba9fb86](https://github.com/miracum/vfps/commit/ba9fb86edf8fc26503b42553c15f6436b0e229dd))


### CI/CD

* added +x to argo cli ([73384f1](https://github.com/miracum/vfps/commit/73384f157496c0c72ce2dca1900a203e4058ea43))
* added buildx setup to allow gha caching ([7cd115b](https://github.com/miracum/vfps/commit/7cd115bf26b49fb14aa0efe81751fc30eec7b598))
* added nightly-running chaos test supported by NBomber stress-test ([#37](https://github.com/miracum/vfps/issues/37)) ([a97cffe](https://github.com/miracum/vfps/commit/a97cffe7086c3ab44c4e2df463b383446b52c631))
* fix chaos testing workflow ([faa7cf6](https://github.com/miracum/vfps/commit/faa7cf615a6fdc2c46b82d39b9a1d75f83116f0d))
* log chaos workflow output ([70ea46a](https://github.com/miracum/vfps/commit/70ea46a86024730c4ff33ef7134f8b1436ecad77))
* set read permissions for lint-pr-title job ([318f55b](https://github.com/miracum/vfps/commit/318f55b54b7675668a12a7ae468cc11e27b4fc50))
* set read permissions for lint-pr-title job ([#41](https://github.com/miracum/vfps/issues/41)) ([318f55b](https://github.com/miracum/vfps/commit/318f55b54b7675668a12a7ae468cc11e27b4fc50))
* use miracum-bot token for release please ([#39](https://github.com/miracum/vfps/issues/39)) ([45b21e4](https://github.com/miracum/vfps/commit/45b21e4b133aeafbdb2ddfd7dd4258e9737860d6))

## [1.1.0](https://github.com/miracum/vfps/compare/v1.0.0...v1.1.0) (2022-11-18)


### Features

* expose metrics on a dedicated port to improve security posture ([#35](https://github.com/miracum/vfps/issues/35)) ([514dba8](https://github.com/miracum/vfps/commit/514dba8907412eba54437a38bf157efa6966f5d8))


### Miscellaneous Chores

* **deps:** bumped jaeger tracing version to re-trigger master ci ([c5cd38e](https://github.com/miracum/vfps/commit/c5cd38e10577c07563b48f1e921444989bef3812))
* replace references to former repo ([#33](https://github.com/miracum/vfps/issues/33)) ([af25cbf](https://github.com/miracum/vfps/commit/af25cbf15b84c36c89952a91431f519e807cf2ff))


### CI/CD

* fixed iter8 tests ([#36](https://github.com/miracum/vfps/issues/36)) ([eebbd70](https://github.com/miracum/vfps/commit/eebbd702aa734323796a5592f0581294ef5322da))

## [1.0.0](https://github.com/miracum/vfps/compare/v0.6.0...v1.0.0) (2022-11-09)


### ⚠ BREAKING CHANGES

* updated to stable .NET 7 (#30)

### Features

* updated to stable .NET 7 ([#30](https://github.com/miracum/vfps/issues/30)) ([69a80ae](https://github.com/miracum/vfps/commit/69a80aecec13fd1d389cf48a741827cd8f79809b))


### Miscellaneous Chores

* **deps:** update docker.io/jaegertracing/all-in-one:1.38 docker digest to 14cf294 ([#28](https://github.com/miracum/vfps/issues/28)) ([7552e15](https://github.com/miracum/vfps/commit/7552e15831a27fd753c46f9b2c5459f5e890ce8a))
* **deps:** update docker.io/library/ubuntu:22.04 docker digest to 7cfe754 ([#29](https://github.com/miracum/vfps/issues/29)) ([c45903a](https://github.com/miracum/vfps/commit/c45903a187fdb8e799ea4a5a8ae9e26591d8815c))


### CI/CD

* another attempt at fixing scorecards ([03ce72f](https://github.com/miracum/vfps/commit/03ce72f5ea56ccdb9647a0e6b14093a46cf19c10))
* bumped cosign installer ([c5d942f](https://github.com/miracum/vfps/commit/c5d942f8e1b28629502532da6df7e669442997d4))
* possibly fixed ossf scorecard ([d93b25a](https://github.com/miracum/vfps/commit/d93b25a3daebda5f937ce20c32da9bc943947470))

## [0.6.0](https://github.com/miracum/vfps/compare/v0.5.1...v0.6.0) (2022-10-31)


### Features

* add support for listing pseudonyms in namespace ([#27](https://github.com/miracum/vfps/issues/27)) ([e9cdd82](https://github.com/miracum/vfps/commit/e9cdd8233db5b377de7a04b26701cd6b40b3f178))
* added caching support for pseudonyms ([#24](https://github.com/miracum/vfps/issues/24)) ([0383aec](https://github.com/miracum/vfps/commit/0383aecdcaf6801a3cacc35358a100aafa843b64))
