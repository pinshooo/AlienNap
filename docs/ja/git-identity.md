# GitHubのnoreplyアドレスでコミットする

1. GitHubの個人アカウントの **Settings → Emails** で **Keep my email addresses private** をオンにし、表示されたGitHubのnoreplyアドレスをコピーします。GitHubが表示したアドレスをそのまま使い、ユーザー名や数値IDから推測しないでください。同じ画面で **Block command line pushes that expose my email** もオンにできます。
2. 初回コミット前に公開用リポジトリ内で、次のようにリポジトリ単位で設定します。`YOUR_GITHUB_NOREPLY` は手順1でコピーしたアドレスに置き換えます。

   ```powershell
   git config --local user.name pinshooo
   git config --local user.email 'YOUR_GITHUB_NOREPLY'
   git var GIT_AUTHOR_IDENT
   git var GIT_COMMITTER_IDENT
   ```

   著者とコミッターの両方が意図した名前とnoreplyアドレスになっていることを確認します。異なる場合は、環境変数 `GIT_AUTHOR_EMAIL` と `GIT_COMMITTER_EMAIL` や、コミット作成ツールによる上書きを確認します。
3. コミット作成後、初回Push前に、公開予定の履歴を手元で確認します。

   ```powershell
   git log --all --format='%ae%n%ce' | Sort-Object -Unique
   git log --all --format='%B'
   ```

   1つ目はコミットに記録された著者とコミッターのアドレスです。2つ目ではコミット本文と `Co-authored-by` や `Signed-off-by` に含まれるアドレスも確認します。個人メールが見つかった場合は、公開予定の参照からそのコミットに到達できなくなるまでPushを保留します。設定変更や `.mailmap` では既存コミットの生データは変わりません。

[GitHubのコミット用メールアドレス設定](https://docs.github.com/en/account-and-profile/how-tos/email-preferences/setting-your-commit-email-address)
